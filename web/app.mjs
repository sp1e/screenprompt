import { FULL_FRAME, LIMITS, PromptModel, coverFieldRect, coverStyle, cropFieldRect, cropRect, cropSize, discardQuestion, editsDocument, imageFilename, fitSize, floorDecimals, frameTime, hasSourceWork, interval, isFullFrame, keepIntervals, markerTimes, missesCover, moveMarkerTime, normalizedRect, readEditsDocument, renderFrame, replaceQuestion, validateEdits } from './lib/domain.mjs';
import { TemporaryStore } from './lib/storage.mjs';
import { CaptureSession, validateMediaBlob } from './lib/capture.mjs';
import { abortable, checkAbort, extensionFor, loadVideo, releaseVideo, seekVideo } from './lib/media.mjs';
import { AnnotationModel, canvasBlob, drawnCovers } from './lib/annotations.mjs';
import { runExport } from './lib/export.mjs';
import { promptZip } from './lib/zip.mjs';
const $ = id => document.getElementById(id);
const model = new PromptModel(), mediaQuery = matchMedia('(prefers-color-scheme: dark)');
const noEdits = (end = 0) => ({ start: 0, end, cuts: [], covers: [], crop: { ...FULL_FRAME } });
let source, output, job, edits = noEdits(), annotation, annotationShot, frameHandle, frameTimer, previewDrawTime = -Infinity, pendingDraw, hasWork = false, previewSeeking = null, previewEpoch = 0, exportIndex = 0, sourceIndex = 0, editsIndex = 0, openingImage = false, markers = [], controlWindow = null, editing = null, undo = null;
// What the page shows: the step on the way, the tab under the video, the chosen marker (its time) and the image row with its choices open.
let step = 'record', tab = 'image', chosen = null, openRow = null, elapsed = 0, liveAudio = '', imageOpener = null, reviewScroll = 0;
const downloadUrls = new Map(), video = $('source-video'), canvas = $('review-canvas'), context = canvas.getContext('2d', { alpha: false }), question = $('question');
// rescue is a finished recording that the check refused: it cannot be opened here, but its only copy can still be downloaded.
let rescue = null, videoLife = new AbortController();
let theme = 'system'; try { theme = localStorage.getItem('screenprompt-theme') || 'system'; } catch {}
if (!['system', 'dark', 'light'].includes(theme)) theme = 'system';
$('theme').value = theme;
function applyTheme() { document.documentElement.dataset.theme = theme === 'system' ? (mediaQuery.matches ? 'dark' : 'light') : theme; if (controlWindow) controlWindow.document.documentElement.dataset.theme = document.documentElement.dataset.theme; }
applyTheme(); mediaQuery.addEventListener('change', () => { if (theme === 'system') applyTheme(); });
$('theme').addEventListener('change', () => { theme = $('theme').value; applyTheme(); try { if (theme === 'system') localStorage.removeItem('screenprompt-theme'); else localStorage.setItem('screenprompt-theme', theme); } catch {} });
// The theme above is set before the cache starts, so a slow cache never shows the wrong theme.
const store = await new TemporaryStore().init();

// ---- Small building blocks
function make(tag, className = '', text = '') { const element = document.createElement(tag); if (className) element.className = className; if (text) element.textContent = text; return element; }
// The control window has its own document and cannot reach the page's symbols, so an icon there gets a copy of the drawing.
function icon(name, size = 18, doc = document) {
  const ns = 'http://www.w3.org/2000/svg', svg = doc.createElementNS(ns, 'svg'), symbol = $(`i-${name}`);
  svg.setAttribute('class', 'ic'); svg.setAttribute('aria-hidden', 'true'); svg.setAttribute('width', size); svg.setAttribute('height', size); svg.setAttribute('viewBox', symbol.getAttribute('viewBox'));
  svg.append(...[...symbol.childNodes].map(node => doc.importNode(node, true))); return svg;
}
function actionButton(iconName, text, label, action, className = 'kn lit') {
  const button = make('button', className); button.type = 'button'; if (iconName) button.append(icon(iconName)); button.append(make('span', '', text));
  if (label) button.setAttribute('aria-label', label); button.addEventListener('click', guard(action)); return button;
}
function number(value) { return value.toFixed(2).replace('.', ','); }
function seconds(time) { return `${number(time)} s`; }
function clock(time) { return `${String(Math.floor(time / 60)).padStart(2, '0')}:${String(Math.floor(time % 60)).padStart(2, '0')}`; }
function capital(text) { return `${text[0].toUpperCase()}${text.slice(1)}`; }
function readNum(id) { return Number($(id).value); }

// ---- Status, errors and questions
function status(text, error = false) { $('status').textContent = text; $('status-row').classList.toggle('f', error); $('status-error').hidden = !error; }
const videoGone = new DOMException('Videon byttes eller rensades.', 'AbortError');
// Every seek in the review ends at once when the video is replaced or cleared, instead of waiting for an event that never comes.
async function seekReview(time, exact = false) { const { signal } = videoLife; try { await seekVideo(video, time, signal, exact); } catch (error) { throw signal.aborted ? videoGone : error; } }
function endReview() { videoLife.abort(); videoLife = new AbortController(); }
function report(error) { if (error === videoGone) return; const refused = error instanceof DOMException && error.name === 'NotAllowedError'; status(error.name === 'AbortError' ? 'Jobbet avbröts. Det tidigare arbetet finns kvar.' : refused ? 'Åtkomsten nekades eller valet avbröts. Det tidigare arbetet finns kvar.' : error.message || 'Jobbet misslyckades.', error.name !== 'AbortError' && !refused); }
function guard(action) { return (...args) => { try { Promise.resolve(action(...args)).catch(report); } catch (error) { report(error); } }; }
// Esc and the first button keep the work; only the second button answers yes. The click on it also gives the browser's picker a fresh activation.
async function ask({ title, text, stay, go, danger = false }) {
  if (isRecording()) throw new Error('Stoppa eller avbryt inspelningen först.');
  if (question.open) return false;
  $('question-title').textContent = title; $('question-text').textContent = text; $('question-stay').textContent = stay; $('question-go').textContent = go; $('question-go').className = danger ? 'kn fa2' : 'kn p';
  question.returnValue = ''; question.showModal(); $('question-stay').focus();
  return new Promise(resolve => question.addEventListener('close', () => resolve(question.returnValue === 'go'), { once: true }));
}
$('question-stay').addEventListener('click', () => question.close('stay'));
$('question-go').addEventListener('click', () => question.close('go'));

// ---- The way: Spela in, Granska, Lämna över. The image editor is a stop within Granska.
const STOPS = ['record', 'review', 'handoff'], HEADINGS = { record: 'record-heading', review: 'review-heading', handoff: 'prompt-heading', annotate: 'annotation-title' };
function stepHeading() { return $(step === 'record' && isRecording() ? 'live-heading' : HEADINGS[step]); }
function showStep(next, focus = null) {
  if (next !== step) {
    // A jump past a cut pauses the video for a moment, so it counts as playing here too.
    if (!video.paused || previewSeeking === previewEpoch) pause();
    if (step === 'review') reviewScroll = scrollY;
    const back = step === 'annotate' && next === 'review'; step = next;
    document.querySelectorAll('[data-step]').forEach(section => { section.hidden = section.dataset.step !== step; });
    controls(); updateFrameBox(); scrollTo(0, back ? reviewScroll : 0);
    if (step === 'handoff' && !job && $('status-error').hidden) status('Du klistrar in och skickar själv i Claude eller Codex.');
  }
  if (focus?.isConnected && !focus.disabled && focus.checkVisibility()) focus.focus({ preventScroll: true });
}
function goTo(stop) { if (annotation) return leaveAnnotation(stop); showStep(stop); }
document.querySelectorAll('[data-stop]').forEach(stop => stop.querySelector('button').addEventListener('click', guard(() => goTo(stop.dataset.stop))));
$('to-handoff').addEventListener('click', () => showStep('handoff'));
$('go-record').addEventListener('click', () => showStep('record'));
function renderBand() {
  const recording = isRecording(), here = step === 'annotate' ? 'review' : step, selected = model.selected().length, text = Boolean($('prompt-draft').value.trim());
  const done = { record: Boolean(source), review: selected > 0, handoff: text };
  for (const stop of document.querySelectorAll('[data-stop]')) {
    const name = stop.dataset.stop, current = name === here, past = STOPS.indexOf(name) < STOPS.indexOf(here) && done[name];
    stop.className = `st ${current ? 'har' : past ? 'klar' : 'kvar'}${recording && name === 'record' ? ' spelar' : ''}`;
    if (current) stop.setAttribute('aria-current', 'step'); else stop.removeAttribute('aria-current');
  }
  $('stop-record-state').textContent = recording ? `Spelar in ${clock(elapsed)}` : source ? `${Math.round(source.duration)} s ${source.recorded ? 'inspelat' : 'importerat'}` : 'Ingen video än';
  $('stop-review-state').textContent = !model.images.length ? 'Inga bilder' : selected === 1 ? '1 bild vald' : `${selected} bilder valda`;
  $('stop-handoff-state').textContent = text ? 'Text klar' : 'Ingen text';
}
// A control that disappears must not take the keyboard focus with it.
function keepFocus() { const active = document.activeElement; if (active && active !== document.body && !active.checkVisibility()) stepHeading().focus({ preventScroll: true }); }

function controls() {
  const recording = isRecording();
  document.documentElement.dataset.job = job?.kind || 'idle';
  document.querySelectorAll('[data-idle]').forEach(el => { el.disabled = Boolean(job); });
  // The image series draws every image from the live edits, so the edit controls wait for it; playback and seeking still interrupt it.
  document.querySelectorAll('[data-source]').forEach(el => { el.disabled = !source || Boolean(job) || openingImage && Boolean(el.closest('.video-tools')); });
  $('open-edits').disabled = !source || Boolean(job) || openingImage;
  $('mark-playhead').disabled = !source || Boolean(job) || openingImage;
  $('start-recording').disabled = Boolean(job) || !isSecureContext || !navigator.mediaDevices?.getDisplayMedia || !globalThis.MediaRecorder;
  $('stop-recording').disabled = !recording; $('stop-recording').hidden = !recording;
  $('cancel-job').disabled = $('cancel-job').hidden = !job;
  $('download-rescue').hidden = !rescue; $('download-rescue').disabled = Boolean(job);
  $('capture-frame').disabled = !source || Boolean(job) || openingImage || model.images.length >= LIMITS.images;
  $('copy-prompt').disabled = !$('prompt-draft').value.trim();
  $('download-package').disabled = Boolean(job) || !$('prompt-draft').value.trim() && !model.selected().length;
  $('mark-time').disabled = !recording || job.session.markers.length >= LIMITS.markers;
  $('control-window').hidden = !globalThis.documentPictureInPicture; $('control-window').disabled = !recording || Boolean(controlWindow);
  document.querySelectorAll('[data-foot]').forEach(el => { el.hidden = el.dataset.foot !== step || recording && el.id === 'start-recording'; });
  $('status-busy').hidden = !job || recording;
  $('foot-note').hidden = !recording && step !== 'record'; $('foot-note').textContent = recording ? liveAudio : '5 min · upp till 720p / 20 fps';
  $('record-idle').hidden = recording; $('record-live').hidden = !recording;
  $('review-tools').hidden = $('video-frame').hidden = !source; $('empty-stage').hidden = Boolean(source);
  renderExport(); renderLive(); renderBand(); renderPromptRow(); syncControlWindow(); renderUndo(); keepFocus();
}
// An export shows the edits it was made from. After a later change it can lack a cover, so it is not handed out until a new export or an undo.
function exportState() { return JSON.stringify({ ...edits, audio: $('export-audio').checked }); }
function renderExport() { const old = Boolean(output) && output.state !== exportState(); $('download-video').disabled = !output || old || Boolean(job); if (output) $('export-info').textContent = old ? 'Den exporterade videon är äldre än redigeringarna. Exportera igen för att ladda ned den.' : output.info; }

// ---- Recording
function isRecording() { return job?.kind === 'capture' && job.session?.state === 'recording'; }
function markTime() { if (!isRecording()) return; const time = job.session.mark(); if (time === null) { status('Du har redan markerat 24 tidpunkter.'); return; } status(`Tidpunkt ${job.session.markers.length} markerad vid ${clock(time)}.`); controls(); }
// The bar is the five minutes a recording can last.
function renderLive() {
  if (!isRecording()) { $('live-marker-list').replaceChildren(); $('record-flags').replaceChildren(); return; }
  const marks = job.session.markers, part = time => `${Math.min(100, time / LIMITS.seconds * 100)}%`;
  $('record-fill').style.width = $('record-head').style.left = part(elapsed);
  if ($('live-marker-list').children.length === marks.length && marks.length) return;
  $('live-marker-count').textContent = `${marks.length} / ${LIMITS.markers}`; $('live-marker-empty').hidden = marks.length > 0;
  $('live-marker-list').replaceChildren(...marks.map((time, i) => { const li = make('li'); li.append(make('span', 'nr', String(i + 1)), make('b', '', `Tidpunkt ${i + 1}`), make('span', 'tal d', clock(time))); return li; }));
  $('record-flags').replaceChildren(...marks.map((time, i) => { const flag = make('span', 'fl', String(i + 1)); flag.style.left = part(time); return flag; }));
}
// Document Picture-in-Picture floats above other programs, so the user can mark while showing another window.
async function openControlWindow() {
  if (controlWindow || !globalThis.documentPictureInPicture || !isRecording()) return;
  const pip = await documentPictureInPicture.requestWindow({ width: 340, height: 160 });
  if (!isRecording()) { pip.close(); return; }
  controlWindow = pip; const doc = pip.document, sheet = doc.createElement('link');
  sheet.rel = 'stylesheet'; sheet.href = new URL('styles.css', location.href).href; doc.head.append(sheet);
  doc.documentElement.lang = 'sv'; doc.documentElement.dataset.theme = document.documentElement.dataset.theme; doc.title = 'ScreenPrompt'; doc.body.className = 'pip';
  const part = (tag, className, id = '') => { const element = doc.createElement(tag); element.className = className; if (id) element.id = id; return element; };
  const band = part('div', 'band'), stop = part('div', 'st har spelar'), sign = part('div', 'sk'), words = part('span', 'stx'), name = part('span', 'sn'), time = part('output', 'sn tal', 'pip-clock');
  name.textContent = 'Spelar in'; time.setAttribute('aria-label', 'Inspelningstid'); words.append(name, time); sign.append(part('span', 'nod'), words); stop.append(sign); band.append(stop);
  const button = (id, iconName, text, className, action, key) => { const element = part('button', className, id), label = part('span', ''); element.type = 'button'; label.textContent = text; element.append(icon(iconName, 20, doc), label); if (key) { const hint = part('kbd', 'tg'); hint.textContent = key; hint.setAttribute('aria-hidden', 'true'); element.setAttribute('aria-keyshortcuts', key); element.append(hint); } element.addEventListener('click', action); return element; };
  const inside = part('div', 'pip-in'), row = part('div', 'rad'); row.append(button('pip-mark', 'flag', 'Markera', 'kn r', markTime, 'M'), button('pip-stop', 'stop', 'Stoppa', 'kn p', () => $('stop-recording').click()));
  inside.append(part('p', 'd li tal', 'pip-count'), row); doc.body.append(band, inside);
  doc.addEventListener('keydown', event => { if (event.key.toLowerCase() === 'm' && !event.repeat && !event.ctrlKey && !event.altKey && !event.metaKey) { event.preventDefault(); markTime(); } });
  pip.addEventListener('pagehide', () => { if (controlWindow === pip) controlWindow = null; controls(); }, { once: true });
  controls(); status('Kontrollfönstret ligger över andra program. Markera med knappen eller M när fönstret har fokus.');
}
function syncControlWindow() {
  if (!controlWindow) return;
  if (!isRecording()) { const pip = controlWindow; controlWindow = null; pip.close(); return; }
  const doc = controlWindow.document, used = job.session.markers.length; doc.getElementById('pip-clock').textContent = $('recording-clock').textContent; doc.getElementById('pip-count').textContent = `${used} av ${LIMITS.markers} tidpunkter markerade`; doc.getElementById('pip-mark').disabled = used >= LIMITS.markers;
}
const storageDescription = store.mode === 'OPFS' ? 'Tillfällig diskcache (OPFS), högst 128 MiB per video. Aktiva filer skyddas mellan flikar; äldre inaktiv cache rensas efter sju dagar eller över 256 MiB.' : 'RAM-reserv: högst 64 MiB totalt för appens videofiler. Större jobb avbryts.';
$('storage-info').textContent = `${storageDescription} Inga projekt sparas automatiskt. Rensa arbete frigör dina tillfälliga filer.`;
$('capabilities').textContent = `${isSecureContext ? 'Säker lokal anslutning.' : 'Inspelning kräver localhost eller HTTPS.'} ${navigator.mediaDevices?.getDisplayMedia && globalThis.MediaRecorder ? 'Skärminspelning finns tillgänglig.' : 'Skärminspelning saknas i denna webbläsare; prova en nyare Chrome eller Edge.'} ${navigator.clipboard?.write && globalThis.ClipboardItem ? 'PNG-urklipp kan användas med tillåtelse.' : 'Bilder kan laddas ned som PNG.'}`;
if (!isSecureContext || !navigator.mediaDevices?.getDisplayMedia || !globalThis.MediaRecorder) status(isSecureContext ? 'Skärminspelning går inte i den här webbläsaren. Importera en video i stället.' : 'Inspelning kräver localhost eller HTTPS. Importera en video i stället.');
async function transact(kind, work, session) {
  if (job) throw new Error('Avsluta det pågående jobbet först.');
  pause(); const current = { kind, controller: new AbortController(), session }; job = current; controls();
  current.done = Promise.resolve().then(() => work(current));
  try { return await current.done; } catch (error) { report(error); } finally { if (job === current) job = null; controls(); }
}
function cancelJob() { if (!job) return; job.controller.abort(); job.session?.cancel(); status('Avbryter jobbet och frigör resurser…'); }
async function releaseOwned(item) { if (!item) return; const blob = await item.result.blob(); for (const [url, entry] of downloadUrls) if (entry.blob === blob) { clearTimeout(entry.timer); URL.revokeObjectURL(url); downloadUrls.delete(url); } URL.revokeObjectURL(item.url); await item.result.dispose(); }
$('cancel-job').addEventListener('click', cancelJob);
$('mark-time').addEventListener('click', markTime);
$('control-window').addEventListener('click', guard(openControlWindow));

// ---- Keys
// M types only in text fields and selects; on the time slider, a checkbox or a button it marks.
const TYPING = 'textarea, select, [contenteditable], input:not([type=range], [type=checkbox], [type=radio], [type=button], [type=submit], [type=reset], [type=file], [type=color])';
// Review keys press the same buttons, so a disabled button also turns its key off. They work only where the video is shown.
document.addEventListener('keydown', event => { if (question.open || step !== 'review' || event.key.toLowerCase() !== 'z' || !(event.ctrlKey || event.metaKey) || event.shiftKey || event.altKey || event.repeat || event.target.closest?.(TYPING) || $('undo-remove').hidden || $('undo-remove').disabled) return; event.preventDefault(); $('undo-remove').click(); });
const REVIEW_KEYS = new Map([['k', 'play-pause'], [',', 'step-back'], ['.', 'step-forward']]);
document.addEventListener('keydown', event => { const key = event.key.toLowerCase(); if ((key !== 'm' && !REVIEW_KEYS.has(key)) || question.open || event.repeat || event.ctrlKey || event.altKey || event.metaKey || event.target.closest?.(TYPING)) return; if (key === 'm' && isRecording()) { event.preventDefault(); markTime(); } else if (step === 'review' && source && !job && !openingImage) { event.preventDefault(); if (key === 'm') markPlayhead(); else $(REVIEW_KEYS.get(key)).click(); } });
$('stop-recording').addEventListener('click', () => { job?.session?.stop(); $('stop-recording').disabled = true; status('Avslutar inspelningen…'); });

// ---- A new video
function fillFields(duration) {
  fillCrop(FULL_FRAME); $('crop-drag').checked = false; $('trim-start').value = '0'; $('trim-end').value = String(floorDecimals(duration)); $('cut-start').value = '0'; $('cut-end').value = String(floorDecimals(Math.min(1, duration))); $('cover-start').value = '0'; $('cover-end').value = String(floorDecimals(duration));
}
async function acceptSource(result, label, signal, marks = [], filename = null) {
  const recorded = filename === null, at = video.currentTime; let url;
  try {
    const blob = await result.blob(); const metadata = await validateMediaBlob(blob, { signal, seconds: recorded ? Infinity : LIMITS.seconds }); if (signal?.aborted) throw new DOMException('Avbruten', 'AbortError');
    url = URL.createObjectURL(blob); endReview(); await loadVideo(video, url, signal); if (signal?.aborted) throw new DOMException('Avbruten', 'AbortError');
    const previous = source, type = result.type || metadata.type; source = { ...metadata, type, result, url, label, recorded, filename: filename ?? `ScreenPrompt-original-${++sourceIndex}.${extensionFor(type)}` }; url = undefined; for (const image of model.images) image.earlier = image.missing;
    if (previous) await releaseOwned(previous); if (recorded) await dropRescue();
    if (output) { await releaseOwned(output); output = null; }
    edits = noEdits(source.duration); editing = null; fillFields(source.duration);
    Object.assign(canvas, fitSize(source.width, source.height)); $('video-frame').style.setProperty('--ar', String(canvas.width / canvas.height)); $('seek').max = source.duration; $('seek').value = '0';
    $('source-info').replaceChildren(make('b', '', label), ` ${seconds(source.duration)} · ${source.width} × ${source.height} · ${(source.size / 1024 ** 2).toFixed(1).replace('.', ',')} MiB · ${source.type}`);
    $('export-info').textContent = 'Exportera igen efter ändringar. Exporten sker i realtid.'; $('recording-clock').textContent = '00:00'; hasWork = true; chosen = null; markers = markerTimes(marks, source.duration); renderEditLists(); renderMarkers();
    // A finished recording leads on, but neither it nor a file that was read pulls the user away while they write the prompt.
    if (step === 'record' || recorded && !document.activeElement?.matches('textarea')) { showTab('image'); showStep('review'); }
    draw(); status(markers.length ? `Videon är klar att granska. Öppna en av ${markers.length} markerade tidpunkter för att ta bilden därifrån.` : 'Videon är klar att granska. Välj en källtid, redigera eller ta en bild.');
  } catch (error) {
    // The old video loads again from its start, so the playhead goes back to where the review shows it.
    if (url) { URL.revokeObjectURL(url); if (source) { try { await loadVideo(video, source.url); await seekReview(at); draw(); } catch (failure) { console.warn('Den tidigare videon kunde inte visas igen.', failure); } } }
    if (source?.result === result) throw error;
    if (!recorded) { await result.dispose(); throw error; }
    await dropRescue(); rescue = { result, filename: `ScreenPrompt-original-${++sourceIndex}.${extensionFor(result.type)}` }; hasWork = true;
    // Cancelling stops the check, not the recording: it is finished and exists nowhere else.
    throw new Error(`${signal?.aborted ? 'Kontrollen avbröts.' : error.message} Inspelningen finns kvar. Välj Ladda ned inspelningen.`, { cause: error });
  }
}
async function dropRescue() { if (!rescue) return; const old = rescue; rescue = null; await releaseOwned(old); }
$('download-rescue').addEventListener('click', guard(async () => { if (!rescue) return; download(await rescue.result.blob(), rescue.filename); status('Inspelningens nedladdning har startats. Prova att öppna filen i en videospelare.'); }));
// What a new video would throw away, or null when nothing is lost.
function sourceLoss() { return source && (source.recorded || undo || hasSourceWork(edits, source.duration, markers, output)) ? replaceQuestion(source.recorded && !source.saved, Boolean(undo), Boolean(source.recorded && source.saved)) : null; }
function recordingQuestion() {
  const loss = sourceLoss(), refused = rescue ? 'Inspelningen som inte gick att öppna försvinner när nästa är klar.' : null;
  if (loss) return { title: 'Ersätta den öppna videon med en ny inspelning?', text: refused ? `${refused} ${loss}` : loss, stay: 'Behåll videon', go: 'Spela in ny' };
  return refused ? { title: 'Starta en ny inspelning?', text: refused, stay: 'Behåll inspelningen', go: 'Spela in ny' } : null;
}
function recordingState(state, details) {
  if (state === 'recording') {
    elapsed = 0; liveAudio = `Mikrofon ${details.microphone ? 'på' : 'av'} · Datorljud ${details.computerAudio ? 'på' : details.requestedComputerAudio ? 'saknas' : 'av'}`;
    $('track-status').textContent = `Faktiska ljudspår: mikrofon ${details.microphone ? 'på' : 'av'}, datorljud ${details.computerAudio ? 'på' : details.requestedComputerAudio ? 'saknas från vald källa' : 'av'}. ${details.width} × ${details.height}, upp till 20 fps · ${details.type}`;
  }
  controls();
  const messages = { choosing: 'Välj skärm, fönster eller flik i webbläsarens dialog.', microphone: 'Väntar på mikrofonens tillåtelse…', recording: 'Inspelning pågår. Stoppa när du har visat det som behövs.', processing: 'Kontrollerar inspelningen…' };
  if (messages[state]) status(messages[state]);
  // The heading takes the focus, never Stoppa: a key pressed once too often must not end the recording.
  if (state === 'recording' && step === 'record') $('live-heading').focus({ preventScroll: true });
}
$('start-recording').addEventListener('click', guard(async () => {
  if (job) return;
  const lost = recordingQuestion();
  if (lost) { if (!await ask(lost)) { status(source ? 'Den öppna videon är kvar.' : 'Inspelningen är kvar.'); return; } if (job) return; }
  // Keep the browser picker in the user activation, before any other async work.
  let displayPromise; try { displayPromise = navigator.mediaDevices.getDisplayMedia({ video: { width: { ideal: 1280 }, height: { ideal: 720 }, frameRate: { ideal: 20, max: 20 } }, audio: $('computer-audio').checked }); } catch (error) { report(error); return; }
  const session = new CaptureSession(store);
  await transact('capture', async current => {
    const result = await session.start({ displayPromise, microphone: $('microphone').checked, computerAudio: $('computer-audio').checked,
      onTick: time => { elapsed = time; $('recording-clock').textContent = clock(time); renderLive(); renderBand(); syncControlWindow(); }, onState: recordingState });
    await acceptSource(result, 'Inspelning', current.controller.signal, session.markers);
  }, session);
}));
$('import-video').addEventListener('change', guard(async event => {
  const file = event.target.files[0]; event.target.value = ''; if (!file) return;
  // A recording exists only here until the user has saved the download from Ladda ned original.
  const loss = sourceLoss();
  if (loss && !await ask({ title: 'Ersätta den öppna videon med filen?', text: loss, stay: 'Behåll videon', go: 'Öppna filen' })) { status('Den öppna videon är kvar.'); return; }
  await transact('import', async current => {
    status('Kontrollerar och läser videon…'); await validateMediaBlob(file, { signal: current.controller.signal });
    const signal = current.controller.signal;
    const sink = await abortable(signal, () => store.createSink({ type: file.type || 'video/webm' }), late => late.abort());
    try { for (let offset = 0; offset < file.size; offset += 4 * 1024 ** 2) await abortable(signal, () => sink.append(file.slice(offset, offset + 4 * 1024 ** 2))); const result = await abortable(signal, () => sink.close(), late => late.dispose()); await acceptSource(result, file.name, signal, [], file.name); $('track-status').textContent = 'Importerad video: befintliga ljudspår ingår som en mix. Separata mikrofon- och datorljudspår visas inte efter import.'; } catch (error) { const cleanup = sink.abort(); if (signal.aborted) cleanup.catch(() => {}); else await cleanup; throw error; }
  });
}));

// ---- Playback
function stopFrameLoop() { if (frameHandle !== undefined) video.cancelVideoFrameCallback?.(frameHandle); clearTimeout(frameTimer); frameHandle = undefined; frameTimer = undefined; }
function draw() { if (!source || video.readyState < 2) return; renderFrame(context, video, frameTime(video.currentTime, source.duration), edits.covers); drawCropFrame(); showTime(video.currentTime, source.duration); }
function showTime(time, duration) { $('seek').value = time; $('time-now').textContent = number(time); $('time-total').textContent = `/ ${seconds(duration)}`; $('seek').setAttribute('aria-valuetext', `${number(time)} av ${seconds(duration)}`); $('playhead').style.left = percent(time); }
async function playFrames(_, metadata) {
  if (video.paused || !source || previewSeeking === previewEpoch) return;
  const epoch = previewEpoch, ranges = keepIntervals(source.duration, edits), time = metadata?.mediaTime ?? video.currentTime, range = ranges.find(r => time >= r.start && time < r.end);
  if (!range) {
    const next = ranges.find(r => r.start > time); if (!next) { pause(); draw(); return; }
    previewSeeking = epoch; video.pause(); stopFrameLoop();
    try { await seekReview(next.start); if (previewEpoch !== epoch || job) return; await video.play(); } catch (error) { if (previewEpoch !== epoch) return; report(error); pause(); } finally { if (previewSeeking === epoch) previewSeeking = null; }
  }
  if (previewEpoch !== epoch || job) return;
  if (performance.now() - previewDrawTime >= 48) { draw(); previewDrawTime = performance.now(); }
  if (!video.paused) { if (video.requestVideoFrameCallback) frameHandle = video.requestVideoFrameCallback(playFrames); else frameTimer = setTimeout(playFrames, 50); }
}
function showPlaying(playing) { $('play-label').textContent = playing ? 'Pausa' : 'Spela'; $('play-pause').classList.toggle('spelar-video', playing); }
function pause() { previewEpoch++; video.pause(); stopFrameLoop(); showPlaying(false); }
// While playback jumps past a cut the video is paused for a moment, but the button says Pausa and must pause.
// A step or seek during Play's awaits pauses and changes the epoch. Chromium can still resolve play() then, so Play stops there.
$('play-pause').addEventListener('click', guard(async () => { if (video.paused && previewSeeking !== previewEpoch) { const epoch = previewEpoch, ranges = keepIntervals(source.duration, edits); if (!ranges.some(r => video.currentTime >= r.start && video.currentTime < r.end)) await seekReview(ranges.find(r => r.start > video.currentTime)?.start ?? ranges[0].start); if (epoch !== previewEpoch) return; try { await video.play(); } catch (error) { if (epoch !== previewEpoch) return; throw error; } if (epoch !== previewEpoch) return; showPlaying(true); void playFrames(); } else { pause(); draw(); } }));
video.addEventListener('ended', () => { pause(); draw(); });
video.addEventListener('seeked', () => { if (video.paused) draw(); });
$('seek').addEventListener('input', guard(async () => { pause(); await seekReview(Number($('seek').value)); draw(); }));
// A step pauses and moves the playhead 0,1 s in source time, inside the decoded file like a marker.
for (const [id, delta] of [['step-back', -.1], ['step-forward', .1]]) $(id).addEventListener('click', guard(async () => { if (!source) return; pause(); const now = video.currentTime, next = Math.min(Math.max(0, now + delta), Math.max(0, source.duration - .05)); if (delta > 0 && next < now) return; await seekReview(next); draw(); }));

// ---- The timeline: flags, what is kept, what is covered, seconds and the playhead on one scale
function percent(time) { return `${source ? Math.min(100, Math.max(0, time / source.duration * 100)) : 0}%`; }
function piece(className, start, end, text = '') { const element = make('span', className); element.style.left = percent(start); element.style.width = percent(end - start); if (text) element.append(make('span', '', text)); return element; }
function renderTimeline() {
  for (const id of ['timeline-flags', 'timeline-track', 'timeline-covers', 'timeline-axis']) $(id).replaceChildren();
  if (!source) { renderHandles(); return; }
  const total = source.duration, wide = (a, b, share) => (b - a) / total >= share, kept = keepIntervals(total, edits);
  let at = 0; for (const range of [...kept, { start: total, end: total }]) { if (range.start - at > .001) $('timeline-track').append(piece('bort', at, range.start, wide(at, range.start, .1) ? 'Borttaget' : '')); if (range.end > range.start) $('timeline-track').append(piece('bit', range.start, range.end)); at = range.end; }
  // Covers at the same time get a row each, so none hides another.
  const rows = []; for (const cover of [...edits.covers].sort((a, b) => a.start - b.start)) {
    let row = rows.findIndex(end => end <= cover.start); if (row < 0) row = rows.length; rows[row] = cover.end;
    const frame = cover.kind === 'frame', element = piece(`tc${frame ? ' ram' : ''}`, cover.start, cover.end, wide(cover.start, cover.end, .1) ? (frame ? 'Ram' : 'Svart ruta') : ''); element.style.top = `${row * 23}px`; if (frame) element.style.boxShadow = `inset 0 0 0 3px ${cover.color}`; $('timeline-covers').append(element);
  }
  $('timeline-covers').style.height = `${Math.max(1, rows.length) * 23 - 3}px`;
  const unit = [.1, .2, .5, 1, 2, 5, 10, 15, 30, 60].find(size => total / size <= 6) ?? 120, label = time => `${String(Number(time.toFixed(1))).replace('.', ',')} s`;
  for (let i = 0; i * unit < total * .92; i++) { const mark = make('span', '', label(i * unit)); mark.style.left = percent(i * unit); $('timeline-axis').append(mark); }
  const end = make('span', '', label(total)); end.style.left = '100%'; $('timeline-axis').append(end);
  markers.forEach((time, i) => { const flag = make('button', `fl${markerImage(time) >= 0 ? ' med' : ''}`, String(i + 1)); flag.type = 'button'; flag.tabIndex = -1; flag.dataset.index = String(i); flag.style.left = percent(time); flag.title = `Tidpunkt ${i + 1}: ${seconds(time)}`; flag.addEventListener('click', guard(() => visitMarker(i))); $('timeline-flags').append(flag); });
  $('playhead').style.left = percent(video.currentTime); syncChosen(); renderHandles();
}
// The cut or cover that is being changed can be dragged at its ends; the fields hold the values.
function editedFields() { return editing ? [editing.field === 'cuts' ? 'cut-start' : 'cover-start', editing.field === 'cuts' ? 'cut-end' : 'cover-end'] : null; }
function renderHandles() {
  const box = $('timeline-handles'), fields = editedFields(); if (!fields || !source) { box.replaceChildren(); return; }
  if (!box.children.length) box.append(make('span', 'mint'), ...fields.map((_, side) => { const edge = make('span', 'kant'); edge.dataset.side = String(side); return edge; }));
  const [start, end] = fields.map(readNum), [mint, first, last] = box.children; mint.style.left = first.style.left = percent(start); mint.style.width = percent(Math.max(0, end - start)); last.style.left = percent(end);
}
$('timeline-handles').addEventListener('pointerdown', event => { const side = event.target.dataset.side; if (side === undefined || !editing || job || openingImage || event.button !== 0) return; event.preventDefault(); event.target.setPointerCapture(event.pointerId); });
$('timeline-handles').addEventListener('pointermove', event => {
  const side = Number(event.target.dataset.side), fields = editedFields(); if (!fields || !event.target.hasPointerCapture?.(event.pointerId)) return;
  const bounds = $('timeline-handles').getBoundingClientRect(), time = Math.min(1, Math.max(0, (event.clientX - bounds.left) / bounds.width)) * source.duration, other = readNum(fields[1 - side]);
  $(fields[side]).value = String(floorDecimals(side ? Math.max(time, Math.min(source.duration, other + .05)) : Math.min(time, Math.max(0, other - .05)))); renderHandles();
});

// ---- Tabs
const tabs = [...document.querySelectorAll('[data-tab]')];
function showTab(name) {
  tab = name; if (name === 'crop' && source) $('crop-drag').checked = true;
  tabs.forEach(button => { const active = button.dataset.tab === name; button.setAttribute('aria-selected', String(active)); button.tabIndex = active ? 0 : -1; });
  document.querySelectorAll('[data-panel]').forEach(panel => { panel.hidden = panel.dataset.panel !== name; }); updateFrameBox();
}
tabs.forEach((button, i) => {
  button.addEventListener('click', () => showTab(button.dataset.tab));
  button.addEventListener('keydown', event => { const to = { ArrowRight: i + 1, ArrowLeft: i - 1, Home: 0, End: tabs.length - 1 }[event.key]; if (to === undefined) return; event.preventDefault(); const next = tabs[(to + tabs.length) % tabs.length]; showTab(next.dataset.tab); next.focus(); });
});

// ---- Edits
function changedEdits(candidate) { validateEdits(source.duration, candidate); edits = candidate; editing = null; hasWork = true; renderEditLists(); draw(); status(`Ändringen syns i granskningen. Exportera videon för att ta med den.${missingNote()}`); }
$('apply-trim').addEventListener('click', guard(() => { changedEdits({ ...edits, start: readNum('trim-start'), end: readNum('trim-end') }); }));
$('add-cut').addEventListener('click', guard(() => { const index = editingIndex('cuts'); if (index < 0 && edits.cuts.length >= 64) throw new Error('Du kan lägga till högst 64 mittklipp.'); const cut = interval(readNum('cut-start'), readNum('cut-end'), source.duration); changedEdits({ ...edits, cuts: placed(edits.cuts, index, cut) }); }));
// Nu fills a time field with the playhead, which is source time like every edit.
document.querySelectorAll('[data-now]').forEach(button => button.addEventListener('click', guard(() => { if (!source) return; const time = floorDecimals(video.currentTime); $(button.dataset.now).value = String(time); renderHandles(); status(`${button.getAttribute('aria-label').slice(4)} är satt till ${String(time).replace('.', ',')} s.`); })));
const RECT_KEYS = ['x', 'y', 'width', 'height'];
function coverKind() { return document.querySelector('input[name="cover-kind"]:checked').value; }
function setCoverKind(kind) { document.querySelector(`input[name="cover-kind"][value="${kind}"]`).checked = true; $('cover-color-field').hidden = kind !== 'frame'; }
function fieldRect(prefix) { return Object.fromEntries(RECT_KEYS.map(key => [key, readNum(`${prefix}-${key}`)])); }
function fillRect(prefix, rect) { for (const key of RECT_KEYS) $(`${prefix}-${key}`).value = String(rect[key]); }
function fillCrop(crop) { fillRect('crop', crop); }
$('add-cover').addEventListener('click', guard(() => { const index = editingIndex('covers'); if (index < 0 && edits.covers.length >= 64) throw new Error('Du kan lägga till högst 64 övertäckningar.'); const cover = { ...interval(readNum('cover-start'), readNum('cover-end'), source.duration), ...normalizedRect(fieldRect('cover')), ...coverStyle({ kind: coverKind(), color: $('cover-color').value }) }; changedEdits({ ...edits, covers: placed(edits.covers, index, cover) }); }));
document.querySelectorAll('input[name="cover-kind"]').forEach(choice => choice.addEventListener('change', () => { setCoverKind(coverKind()); editButtons(); updateFrameBox(); }));
$('review-tools').addEventListener('input', () => { renderHandles(); updateFrameBox(); });
// Ändra loads a cut or a cover into the add fields; the add button then saves it in its place.
function editingIndex(field) { return editing?.field === field ? editing.index : -1; }
function placed(list, index, item) { return index < 0 ? [...list, item] : list.map((old, i) => i === index ? item : old); }
function editButtons() {
  const frame = coverKind() === 'frame', cut = editingIndex('cuts'), cover = editingIndex('covers');
  $('add-cut-label').textContent = cut < 0 ? 'Ta bort mittavsnitt' : `Spara klipp ${cut + 1}`; $('cut-form-title').textContent = cut < 0 ? 'Ta bort en bit' : `Ändra klipp ${cut + 1}`; $('cut-form').classList.toggle('andras', cut >= 0);
  $('add-cover-label').textContent = cover < 0 ? (frame ? 'Lägg till ram' : 'Lägg till svart ruta') : `Spara ${frame ? 'ram' : 'svart ruta'} ${cover + 1}`; $('cover-form').classList.toggle('andras', cover >= 0);
}
// Dragged handles and corners show on the picture before they are saved, so a picture or an export must not leave without them.
function requireSavedEdits() {
  const differs = (from, to, keys) => keys.some(key => Math.abs(from[key] - to[key]) > 1e-6);
  if (editing) {
    const { field, index } = editing, saved = edits[field][index], cut = field === 'cuts', prefix = cut ? 'cut' : 'cover';
    const now = { start: readNum(`${prefix}-start`), end: readNum(`${prefix}-end`), ...(cut ? {} : { ...fieldRect('cover'), kind: coverKind(), color: $('cover-color').value }) };
    const styled = !cut && (now.kind !== saved.kind || now.kind === 'frame' && now.color !== saved.color);
    if (!styled && !differs(now, saved, cut ? ['start', 'end'] : ['start', 'end', ...RECT_KEYS])) return;
    showTab(prefix); $(`add-${prefix}`).focus(); const name = cut ? `klipp ${index + 1}` : `${saved.kind === 'frame' ? 'ram' : 'svart ruta'} ${index + 1}`;
    throw new Error(`Ändringen av ${name} är inte sparad. Välj ${$(`add-${prefix}-label`).textContent} eller avbryt ändringen först.`);
  }
  if (differs(fieldRect('crop'), edits.crop, RECT_KEYS)) { showTab('crop'); $('apply-crop').focus(); throw new Error('Beskärningen är inte använd. Välj Använd beskärning eller Visa hela bilden först.'); }
}
function startEditing(field, index, name) {
  const item = edits[field][index], prefix = field === 'cuts' ? 'cut' : 'cover'; editing = { field, index };
  if (field === 'covers') { setCoverKind(item.kind); if (item.kind === 'frame') $('cover-color').value = item.color; fillRect('cover', item); }
  $(`${prefix}-start`).value = String(item.start); $(`${prefix}-end`).value = String(item.end); showTab(prefix); renderEditLists(); $(`${prefix}-start`).focus();
  status(`Värdena för ${name} är ifyllda. Ändra dem och välj ${$(`add-${prefix}-label`).textContent}.`);
}
function stopEditing(field, index, name) { editing = null; renderEditLists(); $(field === 'cuts' ? 'cut-list' : 'cover-list').children[index]?.querySelector('button')?.focus(); status(`Ändringen av ${name} är avbruten.`); }
function editRow(field, listId, item, index) {
  const name = field === 'cuts' ? 'Klipp' : item.kind === 'frame' ? 'Ram' : 'Svart ruta', itemName = `${name.toLowerCase()} ${index + 1}`, active = editingIndex(field) === index, li = make('li', active ? 'vald' : '');
  const change = actionButton(null, active ? 'Avbryt' : 'Ändra', active ? `Avbryt ändring av ${itemName}` : `Ändra ${itemName}`, () => active ? stopEditing(field, index, itemName) : startEditing(field, index, itemName), 'kn lit q');
  const remove = actionButton(null, 'Ta bort', `Ta bort ${itemName}`, () => removeItem(itemName, listId, index, () => changedEdits({ ...edits, [field]: edits[field].filter((_, i) => i !== index) })), 'kn lit q fa1');
  for (const button of [change, remove]) { button.dataset.source = ''; button.disabled = Boolean(job) || openingImage; }
  li.append(make('span', '', `${name} ${index + 1}: ${number(item.start)}–${seconds(item.end)}`), change, remove); return li;
}
function renderEditLists() {
  const kept = source ? keepIntervals(source.duration, edits) : []; $('keep-info').textContent = $('export-keep').textContent = source ? `Exporten behåller ${seconds(keptSeconds(kept))} av ${seconds(source.duration)}, i ${kept.length} avsnitt.` : '';
  const size = source ? cropSize(source, edits.crop) : null; $('crop-info').textContent = !size ? 'Hela bilden exporteras.' : isFullFrame(edits.crop) ? `Hela bilden exporteras · ${size.width} × ${size.height} px.` : `Beskuren till ${size.width} × ${size.height} px. Exporten och nya bilder visar bara området.`;
  for (const [field, name] of [['cuts', 'cut'], ['covers', 'cover']]) { const count = edits[field].length; $(`${name}-list`).replaceChildren(...edits[field].map((item, index) => editRow(field, `${name}-list`, item, index))); $(`${name}-empty`).hidden = count > 0; $(`tab-${name}-count`).hidden = !count; $(`tab-${name}-count`).textContent = String(count); }
  editButtons(); renderUndo(); renderExport(); renderTimeline(); updateFrameBox(); syncCovers();
}
function keptSeconds(ranges) { return ranges.reduce((sum, range) => sum + range.end - range.start, 0); }
$('apply-crop').addEventListener('click', guard(() => { changedEdits({ ...edits, crop: cropRect(fieldRect('crop')) }); fillCrop(edits.crop); $('crop-drag').checked = false; }));
$('clear-crop').addEventListener('click', guard(() => { fillCrop(FULL_FRAME); changedEdits({ ...edits, crop: { ...FULL_FRAME } }); }));
// The review canvas keeps the whole frame so the crop can be adjusted; the area outside it is dimmed.
function drawCropFrame() {
  if (isFullFrame(edits.crop)) return; const { width, height } = canvas, c = edits.crop, x = c.x * width, y = c.y * height, w = c.width * width, h = c.height * height;
  context.save(); context.fillStyle = 'rgba(0, 0, 0, .6)'; context.fillRect(0, 0, width, y); context.fillRect(0, y + h, width, height - y - h); context.fillRect(0, y, x, h); context.fillRect(x + w, y, width - x - w, h);
  context.strokeStyle = '#fff'; context.lineWidth = Math.max(2, width / 400); context.setLineDash([8, 6]); context.strokeRect(x, y, w, h); context.restore();
}
// How an image is taken now. The edits object is never changed in place, so the image keeps its own covers.
function shotAt(time) { return { time: frameTime(time, source.duration), crop: edits.crop, covers: edits.covers }; }
async function croppedFrame() { const still = document.createElement('canvas'); Object.assign(still, cropSize(source, edits.crop)); try { renderFrame(still.getContext('2d', { alpha: false }), video, frameTime(video.currentTime, source.duration), edits.covers, edits.crop); return await createImageBitmap(still); } finally { still.width = still.height = 1; } }
function relativePoint(event, target) { const bounds = target.getBoundingClientRect(), scale = Math.min(bounds.width / target.width, bounds.height / target.height), width = target.width * scale, height = target.height * scale, left = bounds.left + (bounds.width - width) / 2, top = bounds.top + (bounds.height - height) / 2; return { x: Math.max(0, Math.min(1, (event.clientX - left) / width)), y: Math.max(0, Math.min(1, (event.clientY - top) / height)) }; }

// ---- The rectangle over the video: drag a new one, or its corners
let coverStart;
function between(a, b) { return { x: Math.min(a.x, b.x), y: Math.min(a.y, b.y), width: Math.max(.001, Math.abs(a.x - b.x)), height: Math.max(.001, Math.abs(a.y - b.y)) }; }
function placeFrameBox(rect, color = '') { const box = $('frame-box'); box.hidden = false; box.style.left = `${rect.x * 100}%`; box.style.top = `${rect.y * 100}%`; box.style.width = `${rect.width * 100}%`; box.style.height = `${rect.height * 100}%`; box.style.borderColor = color; }
function boxPrefix() { return tab === 'cover' || tab === 'crop' ? tab : null; }
function updateFrameBox() {
  const prefix = boxPrefix(), rect = prefix && fieldRect(prefix);
  if (!source || !rect || !(rect.width > 0 && rect.height > 0 && rect.x >= 0 && rect.y >= 0 && rect.x + rect.width <= 1.0005 && rect.y + rect.height <= 1.0005)) { $('frame-box').hidden = true; return; }
  placeFrameBox(rect, prefix === 'cover' && coverKind() === 'frame' ? $('cover-color').value : '');
}
canvas.addEventListener('pointerdown', event => { if (!source || job || openingImage || event.button !== 0) return; pause(); coverStart = { ...relativePoint(event, canvas), clientX: event.clientX, clientY: event.clientY }; canvas.setPointerCapture(event.pointerId); });
canvas.addEventListener('pointermove', event => { if (coverStart && Math.abs(event.clientX - coverStart.clientX) >= 4 && Math.abs(event.clientY - coverStart.clientY) >= 4) placeFrameBox(between(coverStart, relativePoint(event, canvas))); });
canvas.addEventListener('pointerup', event => {
  if (!coverStart) return; const end = relativePoint(event, canvas), start = coverStart; coverStart = null;
  // A click only pauses, and a flat drag is no rectangle: neither may replace the values of a cover that is being changed.
  const wide = Math.abs(event.clientX - start.clientX) >= 4, high = Math.abs(event.clientY - start.clientY) >= 4; if (!wide || !high) { updateFrameBox(); if (wide || high) status('Rutan blev för smal och ändrade inget. Dra över en större yta.'); return; }
  const values = between(start, end);
  if (tab === 'crop' && $('crop-drag').checked) { fillCrop(cropFieldRect(values)); updateFrameBox(); $('apply-crop').focus(); status('Beskärningens område är ifyllt. Välj Använd beskärning.'); return; }
  fillRect('cover', coverFieldRect(values)); showTab('cover'); $('add-cover').focus(); status(`Rutans position är ifylld. Ange tiderna och välj ${$('add-cover-label').textContent}.`);
});
canvas.addEventListener('pointercancel', () => { coverStart = null; updateFrameBox(); });
let cornerAnchor = null;
$('frame-box').addEventListener('pointerdown', event => {
  const corner = event.target.dataset.corner, prefix = boxPrefix(); if (!corner || !prefix || !source || job || openingImage || event.button !== 0) return;
  event.preventDefault(); pause(); const rect = fieldRect(prefix); cornerAnchor = { x: corner.endsWith('w') ? rect.x + rect.width : rect.x, y: corner.startsWith('n') ? rect.y + rect.height : rect.y }; event.target.setPointerCapture(event.pointerId);
});
$('frame-box').addEventListener('pointermove', event => { const prefix = boxPrefix(); if (!cornerAnchor || !prefix) return; const rect = between(cornerAnchor, relativePoint(event, canvas)); fillRect(prefix, prefix === 'crop' ? cropFieldRect(rect) : coverFieldRect(rect)); updateFrameBox(); });
for (const type of ['pointerup', 'pointercancel']) $('frame-box').addEventListener(type, () => { if (!cornerAnchor) return; cornerAnchor = null; status(tab === 'crop' ? 'Beskärningens område är ifyllt. Välj Använd beskärning.' : `Rutans position är ifylld. Ange tiderna och välj ${$('add-cover-label').textContent}.`); });

// ---- Downloads and export
function download(blob, filename) { let entry = [...downloadUrls.values()].find(item => item.filename === filename && item.blob === blob); if (!entry) { if (downloadUrls.size >= 16 || [...downloadUrls.values()].reduce((sum, item) => sum + item.blob.size, 0) + blob.size > LIMITS.fileBytes) throw new Error('Vänta tills de pågående nedladdningarna har frigjorts och försök igen.'); const url = URL.createObjectURL(blob); const timer = setTimeout(() => { URL.revokeObjectURL(url); downloadUrls.delete(url); }, 30000); entry = { url, timer, blob, filename }; downloadUrls.set(url, entry); } const link = document.createElement('a'); link.href = entry.url; link.download = filename; document.body.append(link); link.click(); link.remove(); }
function showExport(progress, total) { $('export-progress').value = progress; $('export-time').textContent = `${number(progress * total)} av ${seconds(total)}`; }
$('export-video').addEventListener('click', guard(() => { requireSavedEdits(); return transact('export', async current => {
  const snapshot = structuredClone({ ...edits, audio: $('export-audio').checked }), state = exportState(), total = keptSeconds(keepIntervals(source.duration, edits)); $('export-running').hidden = false; showExport(0, total); status('Exporterar redigerad video i realtid…');
  try { const result = await runExport({ source, snapshot, store, signal: current.controller.signal, onProgress: progress => showExport(progress, total), onHidden: hidden => status(hidden ? 'Exporten är pausad. Visa ScreenPrompt-fliken för att fortsätta.' : 'Exporterar redigerad video i realtid…') }); let url; try { const blob = await result.blob(); await validateMediaBlob(blob, { signal: current.controller.signal, seconds: Infinity }); checkAbort(current.controller.signal); url = URL.createObjectURL(blob); } catch (error) { await result.dispose(); throw error; } const previous = output; output = { result, url, state, filename: `ScreenPrompt-redigerad-${++exportIndex}.${extensionFor(result.type)}`, info: `Redigerad video klar · ${(result.size / 1024 ** 2).toFixed(1).replace('.', ',')} MiB · ${result.type}. Senare ändringar kräver ny export.` }; if (previous) await releaseOwned(previous); status('Den redigerade videon är klar. Ladda ned den separat.'); } finally { $('export-running').hidden = true; }
}); }));
$('export-audio').addEventListener('change', renderExport);
$('download-video').addEventListener('click', guard(async () => { if (!output || output.state !== exportState()) return; download(await output.result.blob(), output.filename); status('Videons nedladdning har startats.'); }));
// The original is the accepted source file itself: no trim, cover, crop or re-encoding.
$('download-original').addEventListener('click', guard(async () => { if (!source) return; download(await source.result.blob(), source.filename); source.saved = true; status('Originalets nedladdning har startats. Filen innehåller inga redigeringar.'); }));

// ---- The image editor
const annotationCanvas = $('annotation-canvas'), tools = [...document.querySelectorAll('[data-tool]')];
let savingAnnotation = false, tool = 'pen';
function disposeAnnotation() { pendingDraw = null; annotation?.dispose(); annotation = null; annotationCanvas.width = 1; annotationCanvas.height = 1; annotationCount(); }
function closeAnnotation(next = 'review') { if (!annotation) return; disposeAnnotation(); controls(); showStep(next, next === 'review' ? imageOpener : null); imageOpener = null; }
// Stäng, Esc and the other stops ask before visible marks are lost; Behåll bilden, Rensa and pagehide close without a question.
async function leaveAnnotation(next = 'review') {
  if (!annotation || savingAnnotation || question.open) return; const loss = discardQuestion(annotation.cursor);
  if (loss && !await ask({ title: 'Stänga utan att behålla markeringarna?', text: loss, stay: 'Fortsätt markera', go: 'Stäng utan att behålla', danger: true })) { status('Bilden är kvar. Välj Behåll bilden för att lägga den i ditt bildurval.'); return; }
  closeAnnotation(next); if (loss) status('Bilden stängdes utan att behållas. Ditt bildurval är oförändrat.'); else if (next === 'review') status('Bilden stängdes. Välj en ny källtid eller öppna en tidpunkt.'); else status('Bilden stängdes utan markeringar.');
}
$('close-annotation').addEventListener('click', guard(() => leaveAnnotation()));
// The open question has its own Esc, which keeps the marks.
document.addEventListener('keydown', event => { if (event.key !== 'Escape' || !annotation || question.open) return; event.preventDefault(); if (!event.repeat) guard(leaveAnnotation)(); }, true);
// The seek waits for a jump in progress and gives the picture that belongs to the playhead, so its covers are the right ones.
async function openFrame(opener = document.activeElement) {
  if (openingImage || annotation) return; if (model.images.length >= LIMITS.images) throw new Error('Du har redan tolv bilder. Ta bort en bild först.');
  requireSavedEdits(); openingImage = true; controls(); pause(); draw(); const epoch = previewEpoch; let opened = false;
  // Leaving Granska while the picture is fetched means that the user no longer wants to mark it.
  const stopped = () => !source || previewEpoch !== epoch || job || step !== 'review' || question.open;
  try {
    await seekReview(video.currentTime, true); if (stopped()) return; annotationShot = { ...shotAt(video.currentTime), at: video.currentTime }; const base = await croppedFrame(); if (stopped()) { base.close(); return; }
    annotationCanvas.width = base.width; annotationCanvas.height = base.height; $('annotation-frame').style.setProperty('--ar', String(base.width / base.height)); annotation = new AnnotationModel(base, annotationCanvas); annotation.render(); opened = true;
  } finally { openingImage = false; controls(); }
  if (!opened) return;
  imageOpener = opener; $('annotation-source').textContent = `Bild ${model.images.length + 1} · ${seconds(annotationShot.at)}`; annotationCount(); showStep('annotate', $('annotation-title')); status('Dra i bilden eller använd positionsfälten.');
}
$('capture-frame').addEventListener('click', guard(() => openFrame($('capture-frame'))));
const THUMBNAIL = 400;
async function thumbnailBlob(image) { const small = document.createElement('canvas'); try { small.width = Math.min(THUMBNAIL, image.width); small.height = Math.max(1, Math.round(small.width * image.height / image.width)); small.getContext('2d').drawImage(image, 0, 0, small.width, small.height); return await canvasBlob(small); } finally { small.width = small.height = 1; } }
// Renders the current time exactly as an exported frame (crop, covers and frames) plus a thumbnail.
async function stillImage() {
  const still = document.createElement('canvas'); Object.assign(still, cropSize(source, edits.crop));
  try { renderFrame(still.getContext('2d', { alpha: false }), video, frameTime(video.currentTime, source.duration), edits.covers, edits.crop); const [blob, small] = await Promise.all([canvasBlob(still), thumbnailBlob(still)]); return { blob, thumbnailUrl: URL.createObjectURL(small) }; }
  finally { still.width = still.height = 1; }
}
async function captureMarkers() {
  if (openingImage || annotation) return; const free = LIMITS.images - model.images.length; if (free <= 0) throw new Error('Du har redan tolv bilder. Ta bort en bild först.');
  requireSavedEdits(); openingImage = true; controls(); pause(); const epoch = previewEpoch, owner = source, total = markers.length; let added = 0;
  // Play does not change the epoch, so playback is checked before every seek as well as after it.
  const stopped = () => source !== owner || previewEpoch !== epoch || job || !video.paused;
  try { for (const time of markers.slice(0, free)) { if (stopped()) break; await seekReview(time, true); if (stopped()) break; draw(); const at = video.currentTime, shot = shotAt(at), image = await stillImage(); if (source !== owner || previewEpoch !== epoch) { URL.revokeObjectURL(image.thumbnailUrl); break; } model.addImage({ ...image, time: at, owner, shot }); added++; } }
  finally { openingImage = false; controls(); if (added && model.images.length) { hasWork = true; renderImages(); } }
  if (source !== owner) return;
  status(added === total ? `${added} bilder från de markerade tidpunkterna är valda för promptpaketet.` : added === free ? `${added} av ${total} tidpunkter blev bilder. Du kan behålla högst tolv bilder.` : `Serien avbröts efter ${added} av ${total} tidpunkter. De tagna bilderna finns kvar.`);
}
$('capture-markers').addEventListener('click', guard(captureMarkers));
function annotationCount() { $('annotation-count').textContent = `${annotation?.cursor ?? 0} / 64`; $('annotation-undo').disabled = !annotation?.cursor; $('annotation-redo').disabled = !annotation || annotation.cursor >= annotation.actions.length; }
function chooseTool(name) { tool = name; tools.forEach(button => button.setAttribute('aria-pressed', String(button.dataset.tool === name))); }
tools.forEach(button => button.addEventListener('click', () => { chooseTool(button.dataset.tool); if (tool === 'text' && !$('annotation-text').value.trim()) { $('annotation-text').focus(); status('Skriv texten först och klicka sedan i bilden där den ska stå.'); } }));
function showSize() { const size = $('annotation-size'); $('annotation-size-value').textContent = size.value; size.style.setProperty('--v', `${(size.value - size.min) / (size.max - size.min) * 100}%`); }
$('annotation-size').addEventListener('input', showSize); showSize();
function actionFrom(points) { return { tool, color: $('annotation-color').value, size: readNum('annotation-size'), text: $('annotation-text').value, points }; }
function annotationError(error) { status(error.message, true); }
function addAnnotation(points) { try { annotation.add(actionFrom(points)); annotationCount(); status('Markeringen är tillagd.'); } catch (error) { annotation.render(); annotationError(error); } }
$('annotation-add').addEventListener('click', () => { if (annotation) addAnnotation([{ x: readNum('annotation-x'), y: readNum('annotation-y') }, { x: readNum('annotation-end-x'), y: readNum('annotation-end-y') }]); });
$('annotation-undo').addEventListener('click', () => { annotation?.undo(); annotationCount(); }); $('annotation-redo').addEventListener('click', () => { annotation?.redo(); annotationCount(); });
annotationCanvas.addEventListener('pointerdown', event => { if (!annotation) return; pendingDraw = [relativePoint(event, annotationCanvas)]; annotationCanvas.setPointerCapture(event.pointerId); });
annotationCanvas.addEventListener('pointermove', event => { if (!pendingDraw) return; const p = relativePoint(event, annotationCanvas); if (tool === 'pen') { if (pendingDraw.length < LIMITS.points) pendingDraw.push(p); } else pendingDraw[1] = p; try { annotation.render(actionFrom(pendingDraw)); } catch (error) { annotationError(error); } });
annotationCanvas.addEventListener('pointerup', event => { if (!pendingDraw) return; const points = pendingDraw; pendingDraw = null; if (points.length < LIMITS.points) points.push(relativePoint(event, annotationCanvas)); addAnnotation(points); });
annotationCanvas.addEventListener('pointercancel', () => { pendingDraw = null; annotation?.render(); });
$('save-annotation').addEventListener('click', guard(async () => { if (!annotation || savingAnnotation) return; savingAnnotation = true; try { const { at, ...taken } = annotationShot, shot = { ...taken, drawn: drawnCovers(annotation.visible, taken.crop) }, blob = await annotation.flatten(); const small = await thumbnailBlob(annotationCanvas); model.addImage({ blob, thumbnailUrl: URL.createObjectURL(small), time: at, owner: source, shot }); hasWork = true; renderImages(); closeAnnotation(); status('Den utplattade bilden är vald för promptpaketet.'); } finally { savingAnnotation = false; } }));

// ---- Marked times
// Marks from review join the marks from the recording, so the image series and the edits file cover both.
function markPlayhead() {
  if (!source || job || annotation || openingImage) return; if (markers.length >= LIMITS.markers) { status('Du har redan markerat 24 tidpunkter.'); return; }
  const next = markerTimes([...markers, video.currentTime], source.duration), added = next.find(time => !markers.includes(time));
  if (next.length === markers.length || added === undefined) { status('Det finns redan en tidpunkt inom 0,25 s.'); return; }
  markers = next; chosen = added; hasWork = true; renderMarkers(); status(`Tidpunkt ${next.indexOf(added) + 1} markerad vid ${seconds(added)}.`);
}
$('mark-playhead').addEventListener('click', guard(markPlayhead));
$('undo-remove').addEventListener('click', guard(undoRemove));
// The place in the list of the image that was taken at a marker in this video, or -1.
function markerImage(time) { return model.images.findIndex(image => image.owner === source && Math.abs(image.time - time) <= .06); }
function markerChip(time, i) {
  const li = make('li'), chip = make('button', 'chip'), words = make('span'), image = markerImage(time); chip.type = 'button'; chip.dataset.source = ''; chip.disabled = !source || Boolean(job) || openingImage; chip.dataset.index = String(i);
  words.append(make('b', '', seconds(time)), make('span', 'd ls', image < 0 ? 'Ingen bild än' : `Bild ${image + 1}`)); chip.append(make('span', `nr${image < 0 ? '' : ' med'}`, String(i + 1)), words);
  chip.setAttribute('aria-label', `Tidpunkt ${i + 1}: ${seconds(time)}, ${image < 0 ? 'ingen bild än' : `bild ${image + 1}`}`); chip.addEventListener('click', guard(() => visitMarker(i))); li.append(chip); return li;
}
function renderMarkers() {
  if (!markers.includes(chosen)) chosen = null;
  $('marker-count').textContent = `${markers.length} / ${LIMITS.markers}`; $('capture-markers').hidden = !markers.length; $('marker-list').replaceChildren(...markers.map(markerChip));
  $('marker-help').textContent = markers.length ? 'Öppna en tidpunkt för att ta och markera bilden därifrån, eller ta omarkerade bilder vid alla tidpunkter på en gång.' : 'Tryck på M när videon visar något som ska bli en bild, eller välj Ta bild direkt.';
  renderTimeline(); renderUndo();
}
// The choice is shown without building the list again, so the focus stays on the chip.
function syncChosen() {
  const index = markers.indexOf(chosen), time = markers[index], name = `tidpunkt ${index + 1}`;
  for (const item of document.querySelectorAll('#marker-list [data-index], #timeline-flags [data-index]')) { const active = Number(item.dataset.index) === index; item.classList.toggle('vald', active); if (item.classList.contains('chip')) item.setAttribute('aria-pressed', String(active)); }
  $('marker-actions').hidden = index < 0; if (index < 0) return;
  $('marker-selected').textContent = `Tidpunkt ${index + 1}: ${seconds(time)}`; $('marker-open').setAttribute('aria-label', `Öppna bild vid ${name}, ${seconds(time)}`); $('marker-go').setAttribute('aria-label', `Gå till ${name}, ${seconds(time)}`); $('marker-move').setAttribute('aria-label', `Flytta hit: ${name} till spelhuvudet`); $('marker-remove').setAttribute('aria-label', `Ta bort ${name}`);
}
async function visitMarker(index) { if (openingImage || job || !source) return; const time = markers[index]; chosen = time; syncChosen(); if (tab !== 'image') showTab('image'); pause(); await seekReview(time); draw(); status(`Spelhuvudet står vid tidpunkt ${index + 1}, ${seconds(time)}.`); }
$('marker-go').addEventListener('click', guard(() => visitMarker(markers.indexOf(chosen))));
$('marker-open').addEventListener('click', guard(async () => { if (model.images.length >= LIMITS.images) throw new Error('Du har redan tolv bilder. Ta bort en bild först.'); pause(); await seekReview(chosen); draw(); await openFrame($('marker-open')); }));
$('marker-move').addEventListener('click', guard(() => moveMarker(markers.indexOf(chosen))));
$('marker-remove').addEventListener('click', guard(() => { const index = markers.indexOf(chosen); if (index < 0) return; removeItem(`tidpunkt ${index + 1}`, 'marker-list', index, () => { markers = markers.filter((_, i) => i !== index); renderMarkers(); }); }));
function moveMarker(index) {
  if (!source || job || annotation || openingImage) return; const moved = moveMarkerTime(markers, index, video.currentTime, source.duration);
  if (!moved) { status('Det finns redan en tidpunkt inom 0,25 s.'); return; }
  markers = moved.markers; chosen = markers[moved.index]; hasWork = true; renderMarkers(); status(`Tidpunkt ${moved.index + 1} flyttad till ${seconds(chosen)}.`);
}

// ---- Undo of the latest removal
// An image removal keeps the image object, so its thumbnail URL lives until the undo ends.
function undoState() { return { edits, markers, images: model.revision }; }
function dropUndo() { if (undo?.image) URL.revokeObjectURL(undo.image.thumbnailUrl); undo = null; }
function removeItem(name, listId, index, remove, image = null) {
  dropUndo(); const before = { edits, markers }; remove(); undo = { name, listId, index, before, image, after: undoState() }; renderUndo();
  const removed = `${capital(name)} togs bort.`; if ($('undo-remove').disabled) { status(removed); return; }
  $('undo-remove').focus(); status(`${removed} Tryck på Ångra eller Ctrl+Z om det var fel.`);
}
function renderUndo() {
  const now = undoState(); if (undo && (undo.after.edits !== now.edits || undo.after.markers !== now.markers || undo.after.images !== now.images)) dropUndo(); const button = $('undo-remove');
  button.hidden = !undo; button.disabled = !undo || Boolean(job) || openingImage; button.setAttribute('aria-label', undo ? `Ångra borttagning av ${undo.name}` : 'Ångra borttagning');
}
const LIST_TABS = { 'marker-list': 'image', 'cut-list': 'cut', 'cover-list': 'cover' };
function undoRemove() {
  renderUndo(); if (!undo || job || annotation || openingImage) return; const { name, listId, index, before, image } = undo;
  if (image) { model.restore(image, index); undo = null; hasWork = true; renderImages(); }
  else { undo = null; if (edits !== before.edits) editing = null; if (listId === 'marker-list') chosen = before.markers[index]; edits = before.edits; markers = before.markers; hasWork = true; showTab(LIST_TABS[listId]); renderEditLists(); renderMarkers(); draw(); }
  // The focus goes to what came back: its chip, its Fler val or its last button.
  const row = $(listId).children[index], buttons = row?.querySelectorAll('button'); (row?.querySelector('.chip, .fler') ?? buttons?.[buttons.length - 1])?.focus(); status(`${capital(name)} är tillbaka.${missingNote(image ? model.selected().filter(item => item === image) : undefined)}`);
}

// ---- Images for the prompt
// Upp and Ned keep focus on the moved image; at the first or last place focus goes to the other direction.
function moveImage(image, direction) {
  const place = model.move(image.id, direction); if (place < 0) return;
  hasWork = true; openRow = image.id; renderImages(); const row = $('image-list').children[place], up = row.querySelector('[data-move="-1"]'), down = row.querySelector('[data-move="1"]'), ahead = direction < 0 ? up : down;
  (ahead.disabled ? (direction < 0 ? down : up) : ahead).focus(); status(`Bild ${place - direction + 1} flyttad till plats ${place + 1}.`);
}
async function copyImage(image, i) {
  const name = imageFilename(i + 1, image.time);
  try { if (!navigator.clipboard?.write || !globalThis.ClipboardItem) throw new Error('PNG-urklipp saknas.'); await navigator.clipboard.write([new ClipboardItem({ 'image/png': image.blob })]); status(`Bild ${i + 1} är kopierad som PNG. Kontrollera inklistringen i mottagarappen.${missingNote([image])}`); }
  catch { download(image.blob, name); status(`PNG-urklipp kunde inte användas. Bild ${i + 1} laddas ned i stället.${missingNote([image])}`); }
}
function thumbnail(image, i, alt = `Bild ${i + 1} vid ${seconds(image.time)}`) { const box = make('span', 'mini'), img = make('img'); img.src = image.thumbnailUrl; img.alt = alt; img.loading = 'lazy'; box.append(img); return box; }
function imageRow(image, i) {
  const li = make('li', 'bi'), label = make('label', 'kr'), checkbox = make('input'), words = make('span'), more = make('button', 'kn ik q fler'), actions = make('div', 'image-actions'), name = imageFilename(i + 1, image.time);
  li.dataset.id = image.id; checkbox.type = 'checkbox'; checkbox.checked = image.selected; checkbox.addEventListener('change', () => { image.selected = checkbox.checked; hasWork = true; li.classList.toggle('ovald', !image.selected); renderHandoff(); syncCovers(); controls(); }); li.classList.toggle('ovald', !image.selected);
  words.append(make('b', '', `Bild ${i + 1}`), make('span', 'bitext', seconds(image.time))); label.append(checkbox, words);
  more.type = 'button'; more.addEventListener('click', () => { openRow = openRow === image.id ? null : image.id; syncRows(); });
  const up = actionButton('arrow-up', 'Flytta upp', `Flytta bild ${i + 1} uppåt`, () => moveImage(image, -1)), down = actionButton('arrow-down', 'Flytta ned', `Flytta bild ${i + 1} nedåt`, () => moveImage(image, 1)); up.dataset.move = '-1'; down.dataset.move = '1'; up.disabled = i === 0; down.disabled = i === model.images.length - 1;
  actions.append(actionButton('copy', 'Kopiera PNG', `Kopiera bild ${i + 1} som PNG`, () => copyImage(image, i)), actionButton('download', 'Ladda ned', `PNG: ladda ned bild ${i + 1}`, () => { download(image.blob, name); status(`Bild ${i + 1} laddas ned som ${name}.${missingNote([image])}`); }), up, down,
    actionButton('trash', 'Ta bort', `Ta bort bild ${i + 1}`, () => removeItem(`bild ${i + 1}`, 'image-list', i, () => { model.remove(image.id); renderImages(); }, image), 'kn lit fa1'));
  li.append(thumbnail(image, i), label, more, missingRow(`missing-${image.id}`), actions); return li;
}
function syncRows() { [...$('image-list').children].forEach((li, i) => { const open = li.dataset.id === openRow, more = li.querySelector('.fler'); li.classList.toggle('opp', open); more.setAttribute('aria-expanded', String(open)); more.setAttribute('aria-label', `${open ? 'Dölj' : 'Fler'} val för bild ${i + 1}`); more.title = open ? 'Dölj val' : 'Fler val'; more.replaceChildren(icon(open ? 'chevron-up' : 'more', 20)); }); }
// An image is a finished picture, so a black cover added to the video later is not in it. The edits belong to the open video:
// an image keeps the answer it had when the video was replaced (earlier), also when the same file is opened again.
function missingRow(id = '') { const row = make('span', 'saknar'); if (id) row.id = id; row.hidden = true; row.append(icon('warning'), make('span', '', 'En svart ruta saknas i bilden. Ta om bilden.')); return row; }
function sameVideo(a, b) { return a === b || Boolean(a && b) && a.size === b.size && a.width === b.width && a.height === b.height && Math.abs(a.duration - b.duration) <= .1; }
function syncCovers() {
  for (const image of model.images) image.missing = Boolean(image.earlier) || sameVideo(image.owner, source) && missesCover(image.shot, edits.covers);
  model.images.forEach((image, i) => {
    const shown = Boolean(image.missing && image.selected), row = $('image-list').children[i], box = row?.querySelector('input');
    for (const note of [row, $('handoff-rows').children[i + 1]].map(place => place?.querySelector('.saknar'))) if (note) note.hidden = !shown;
    if (shown) box?.setAttribute('aria-describedby', `missing-${image.id}`); else box?.removeAttribute('aria-describedby');
  });
}
// The same warning for the status row, with a space first so that it can follow another sentence.
function missingNote(images = model.selected()) {
  const places = model.images.flatMap((image, i) => image.missing && images.includes(image) ? [i + 1] : []); if (!places.length) return '';
  return places.length === 1 ? ` Bild ${places[0]} saknar en svart ruta. Ta om bilden.` : ` Bild ${places.slice(0, -1).join(', ')} och ${places.at(-1)} saknar en svart ruta. Ta om bilderna.`;
}
function renderImages() {
  $('image-count').textContent = `${model.images.length} / ${LIMITS.images}`; $('image-empty').hidden = Boolean(model.images.length); $('image-help').hidden = !model.images.length;
  $('image-list').replaceChildren(...model.images.map(imageRow)); syncRows(); renderMarkers(); renderHandoff(); syncCovers(); controls();
}

// ---- What goes along: one row for the prompt, one for each image, one for the video
function answer(yes) { const cell = make('td'); if (!yes) { cell.append(make('span', 'nej', 'Nej')); return cell; } const mark = make('span', 'ja'); mark.append(icon('check'), make('span', 'sr', 'Ja')); cell.append(mark); return cell; }
function handoffRow(head, copied, packed, className = '') { const row = make('tr', className), cell = make('th'); cell.scope = 'row'; cell.append(...head); row.append(cell, answer(copied), answer(packed)); return row; }
function renderHandoff() {
  const images = model.images.map((image, i) => { const line = make('div', 'bildrad'), words = make('span'), title = make('span'); title.append(make('b', '', `Bild ${i + 1}`), ` · ${seconds(image.time)}`); words.append(title, make('br'), actionButton(null, 'Kopiera PNG', `Kopiera bild ${i + 1} som PNG`, () => copyImage(image, i), 'lank')); line.append(thumbnail(image, i, ''), words, missingRow()); return handoffRow([line], false, image.selected, image.selected ? '' : 'ovald'); });
  $('handoff-rows').replaceChildren(promptRow(), ...images, handoffRow([make('b', '', 'Videon'), make('span', 'bitext li', 'Laddar du ned separat under Exportera')], false, false));
}
function promptRow() { const text = Boolean($('prompt-draft').value.trim()), row = handoffRow([make('b', '', 'Prompten'), make('span', 'bitext li', text ? 'Ditt aktuella utkast' : 'Ingen text än')], text, text); row.dataset.text = String(text); return row; }
function renderPromptRow() { const row = $('handoff-rows').firstElementChild; if (row && row.dataset.text !== String(Boolean($('prompt-draft').value.trim()))) row.replaceWith(promptRow()); }

// ---- Prompt text
// Bevarat original has no undo, so another text replaces it only after a yes.
function originalAtRisk(text) { return Boolean(model.original.trim()) && text !== model.original; }
const ORIGINAL_QUESTION = { title: 'Ersätt det bevarade originalunderlaget?', text: 'Den tidigare texten försvinner.', stay: 'Behåll originalet', go: 'Ersätt originalet' };
$('commit-original').addEventListener('click', guard(async () => { const text = $('original-input').value; if (!text.trim()) { status('Skriv eller klistra in originalunderlaget först.'); $('original-input').focus(); return; } if (originalAtRisk(text) && !await ask(ORIGINAL_QUESTION)) { status('Det bevarade originalunderlaget är oförändrat.'); return; } model.commit(text); $('original-text').value = model.original; $('original-details').open = true; hasWork = true; status('Originalunderlaget är bevarat. Skapa ett utkast eller redigera ditt befintliga utkast.'); }));
$('generate-draft').addEventListener('click', guard(async () => {
  const current = $('prompt-draft').value, typed = $('original-input').value, original = typed.trim() ? typed : model.original; if (!original.trim()) { status('Skriv eller klistra in originalunderlaget först.'); $('original-input').focus(); return; }
  const lost = originalAtRisk(original), wanted = current && current !== original && current !== model.original ? { title: 'Ersätt ditt nuvarande utkast med originalunderlaget?', text: `Utkastet försvinner.${lost ? ' Den tidigare bevarade texten försvinner också.' : ''}`, stay: 'Behåll utkastet', go: 'Ersätt utkastet' } : lost ? ORIGINAL_QUESTION : null;
  if (wanted && !await ask(wanted)) { status('Utkastet och det bevarade originalunderlaget är oförändrade.'); return; }
  if (original !== model.original) { model.commit(original); $('original-text').value = model.original; } $('prompt-draft').value = model.generate(); controls(); hasWork = true; $('prompt-draft').focus(); status('Utkastet innehåller originalunderlaget. Redigera det innan du kopierar.');
}));
$('prompt-draft').addEventListener('input', guard(() => { hasWork = true; controls(); model.setDraft($('prompt-draft').value); }));
$('original-input').addEventListener('input', () => { hasWork = true; });
$('copy-prompt').addEventListener('click', guard(async () => { model.setDraft($('prompt-draft').value); try { if (!navigator.clipboard?.writeText) throw new Error('Texturklipp saknas.'); await navigator.clipboard.writeText(model.draft); status('Ditt aktuella promptutkast är kopierat.'); } catch { $('prompt-draft').focus(); $('prompt-draft').select(); status('Urklipp nekades. Utkastet är markerat; använd Ctrl+C eller kopiera via menyn.', true); } }));
$('download-package').addEventListener('click', guard(() => transact('package', async current => { if ([...downloadUrls.values()].some(item => item.filename === 'ScreenPrompt-promptpaket.zip')) throw new Error('Det senaste promptpaketets nedladdning pågår. Vänta högst 30 sekunder innan du skapar ett nytt.'); model.setDraft($('prompt-draft').value); const selected = model.selected().map(image => ({ blob: image.blob })), draft = model.draft; const blob = await promptZip(draft, selected); if (current.controller.signal.aborted) throw new DOMException('Avbruten', 'AbortError'); download(blob, 'ScreenPrompt-promptpaket.zip'); status(`Promptpaketet innehåller aktuellt utkast och ${selected.length} valda PNG-bilder.${missingNote()}`); })));

// ---- Clearing, the edits file and leaving the page
async function reset() {
  if (job) { const pending = job.done; cancelJob(); await pending?.catch(() => {}); }
  pause(); disposeAnnotation(); endReview(); releaseVideo(video);
  await dropRescue(); if (source) { await releaseOwned(source); source = null; }
  if (output) { await releaseOwned(output); output = null; }
  for (const [url, entry] of downloadUrls) { clearTimeout(entry.timer); URL.revokeObjectURL(url); } downloadUrls.clear(); dropUndo(); model.images.forEach(image => URL.revokeObjectURL(image.thumbnailUrl)); model.images = []; model.original = ''; model.draft = '';
  for (const id of ['original-input', 'original-text', 'prompt-draft']) $(id).value = ''; edits = noEdits(); editing = null; markers = []; chosen = openRow = null; elapsed = 0; renderEditLists(); renderImages(); canvas.width = canvas.height = 1;
  $('source-info').textContent = 'Ingen video vald.'; $('export-info').textContent = 'Videoexport sker i realtid. Under exporten pausas granskningen.'; $('track-status').textContent = 'Inga ljudspår har spelats in.'; $('recording-clock').textContent = '00:00'; showTime(0, 0); $('seek').max = '0'; hasWork = false; showTab('image'); showStep('record'); controls(); status('Arbetsytan är rensad.');
}
$('reset-work').addEventListener('click', guard(async () => { if ((hasWork || job || source) && !await ask({ title: 'Rensa allt arbete?', text: 'Videon, bilderna, redigeringarna och texten försvinner.', stay: 'Behåll arbetet', go: 'Rensa arbete', danger: true })) { status('Arbetsytan är oförändrad.'); return; } await reset(); }));
// Saving writes times and rectangles only; opening checks the file against the loaded video before anything changes.
$('save-edits').addEventListener('click', guard(() => { if (!source) return; download(new Blob([editsDocument(source, edits, markers)], { type: 'application/json' }), `${source.filename.replace(/\.[^.]+$/, '')}-redigeringar-${++editsIndex}.json`); status('Redigeringarna laddas ned som JSON. Öppna samma video först när du vill fortsätta.'); }));
$('open-edits').addEventListener('change', guard(async event => {
  const file = event.target.files[0], owner = source; event.target.value = ''; if (!file || !owner) return;
  if (file.size > 256 * 1024) throw new Error('Filen med redigeringar får vara högst 256 KiB.');
  let text; try { text = await file.text(); } catch { throw new Error('Filen kunde inte läsas. Välj den igen.'); }
  const changed = () => source !== owner || job || openingImage, busy = 'Videon byttes, ett jobb startade eller bilder togs medan filen lästes. Redigeringarna är oförändrade.'; if (changed()) { status(busy); return; }
  const opened = readEditsDocument(text, source), count = (n, one, many) => `${n} ${n === 1 ? one : many}`;
  const replaces = edits.cuts.length || edits.covers.length || markers.length || edits.start > 0 || edits.end < floorDecimals(source.duration) || edits.crop.width < 1 || edits.crop.height < 1;
  if (replaces && !await ask({ title: 'Ersätt dina nuvarande redigeringar med filens?', text: 'Trimning, klipp, övertäckningar, beskärning och tidpunkter byts ut.', stay: 'Behåll mina', go: 'Ersätt med filens' })) { status('Redigeringarna är oförändrade.'); return; }
  if (changed()) { status(busy); return; }
  changedEdits(opened.edits); markers = opened.markers; renderMarkers(); $('trim-start').value = String(opened.edits.start); $('trim-end').value = String(opened.edits.end); fillCrop(opened.edits.crop); updateFrameBox();
  status(`Redigeringarna är öppnade: ${count(opened.edits.cuts.length, 'mittklipp', 'mittklipp')}, ${count(opened.edits.covers.length, 'övertäckning', 'övertäckningar')} och ${count(opened.markers.length, 'tidpunkt', 'tidpunkter')}.${missingNote()}`);
}));
addEventListener('beforeunload', event => { if (hasWork || job) { event.preventDefault(); event.returnValue = ''; } });
addEventListener('pagehide', () => { controlWindow?.close(); job?.controller.abort(); job?.session?.cancel(); pause(); releaseVideo(video); annotation?.dispose(); if (source) URL.revokeObjectURL(source.url); if (output) URL.revokeObjectURL(output.url); for (const [url, entry] of downloadUrls) { clearTimeout(entry.timer); URL.revokeObjectURL(url); } dropUndo(); model.images.forEach(image => URL.revokeObjectURL(image.thumbnailUrl)); void store.dispose(); });
renderImages();
