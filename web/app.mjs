import { FULL_FRAME, LIMITS, PromptModel, coverFieldRect, coverStyle, cropFieldRect, cropRect, cropSize, discardQuestion, editsDocument, imageFilename, fitSize, floorDecimals, frameTime, hasSourceWork, interval, isFullFrame, keepIntervals, markerTimes, moveMarkerTime, normalizedRect, readEditsDocument, renderFrame, replaceQuestion, validateEdits } from './lib/domain.mjs';
import { TemporaryStore } from './lib/storage.mjs';
import { CaptureSession, validateMediaBlob } from './lib/capture.mjs';
import { abortable, checkAbort, extensionFor, loadVideo, releaseVideo, seekVideo } from './lib/media.mjs';
import { AnnotationModel, canvasBlob } from './lib/annotations.mjs';
import { runExport } from './lib/export.mjs';
import { promptZip } from './lib/zip.mjs';
const $ = id => document.getElementById(id);
const model = new PromptModel(), mediaQuery = matchMedia('(prefers-color-scheme: dark)');
let source, output, job, edits = { start: 0, end: 0, cuts: [], covers: [], crop: { ...FULL_FRAME } }, annotation, annotationTime, frameHandle, frameTimer, previewDrawTime = -Infinity, pendingDraw, hasWork = false, previewSeeking = null, previewEpoch = 0, exportIndex = 0, sourceIndex = 0, editsIndex = 0, openingImage = false, markers = [], controlWindow = null, editing = null, undo = null;
const downloadUrls = new Map(), video = $('source-video'), canvas = $('review-canvas'), context = canvas.getContext('2d', { alpha: false });
// rescue is a finished recording that the check refused: it cannot be opened here, but its only copy can still be downloaded.
let rescue = null, videoLife = new AbortController();
let theme = 'system'; try { theme = localStorage.getItem('screenprompt-theme') || 'system'; } catch {}
if (!['system', 'dark', 'light'].includes(theme)) theme = 'system';
$('theme').value = theme;
function applyTheme() { document.documentElement.dataset.theme = theme === 'system' ? (mediaQuery.matches ? 'dark' : 'light') : theme; }
applyTheme(); mediaQuery.addEventListener('change', () => { if (theme === 'system') applyTheme(); });
$('theme').addEventListener('change', () => { theme = $('theme').value; applyTheme(); try { if (theme === 'system') localStorage.removeItem('screenprompt-theme'); else localStorage.setItem('screenprompt-theme', theme); } catch {} });
// The theme above is set before the cache starts, so a slow cache never shows the wrong theme.
const store = await new TemporaryStore().init();
const narrowWorkspace = matchMedia('(max-width: 960px)'), promptPanel = $('prompt-heading').closest('section');
function placePromptPanel() { if (narrowWorkspace.matches) document.querySelector('.video-tools').before(promptPanel); else document.querySelector('.workspace-grid').append(promptPanel); }
placePromptPanel(); narrowWorkspace.addEventListener('change', placePromptPanel);
function status(text, error = false) { $('status').textContent = text; $('status').classList.toggle('error', error); }
const videoGone = new DOMException('Videon byttes eller rensades.', 'AbortError');
// Every seek in the review ends at once when the video is replaced or cleared, instead of waiting for an event that never comes.
async function seekReview(time, exact = false) { const { signal } = videoLife; try { await seekVideo(video, time, signal, exact); } catch (error) { throw signal.aborted ? videoGone : error; } }
function endReview() { videoLife.abort(); videoLife = new AbortController(); }
function report(error) { if (error === videoGone) return; const refused = error instanceof DOMException && error.name === 'NotAllowedError'; status(error.name === 'AbortError' ? 'Jobbet avbröts. Det tidigare arbetet finns kvar.' : refused ? 'Åtkomsten nekades eller valet avbröts. Det tidigare arbetet finns kvar.' : error.message || 'Jobbet misslyckades.', error.name !== 'AbortError' && !refused); }
function guard(action) { return (...args) => { try { Promise.resolve(action(...args)).catch(report); } catch (error) { report(error); } }; }
function controls() {
  document.documentElement.dataset.job = job?.kind || 'idle';
  document.querySelectorAll('[data-idle]').forEach(el => { el.disabled = Boolean(job); });
  // The image series draws every image from the live edits, so the edit controls wait for it; playback and seeking still interrupt it.
  document.querySelectorAll('[data-source]').forEach(el => { el.disabled = !source || Boolean(job) || openingImage && Boolean(el.closest('.video-tools')); });
  $('open-edits').disabled = !source || Boolean(job) || openingImage;
  $('mark-playhead').disabled = !source || Boolean(job) || openingImage;
  $('start-recording').disabled = Boolean(job) || !isSecureContext || !navigator.mediaDevices?.getDisplayMedia || !globalThis.MediaRecorder;
  $('stop-recording').disabled = job?.kind !== 'capture' || job.session?.state !== 'recording';
  $('cancel-job').disabled = !job;
  renderExport(); $('download-rescue').closest('p').hidden = !rescue; $('download-rescue').disabled = Boolean(job);
  $('capture-frame').disabled = !source || Boolean(job) || openingImage || model.images.length >= LIMITS.images;
  $('copy-prompt').disabled = !$('prompt-draft').value.trim();
  $('download-package').disabled = !$('prompt-draft').value.trim() && !model.selected().length;
  const recording = isRecording();
  $('mark-time').disabled = !recording || job.session.markers.length >= LIMITS.markers;
  $('control-window').hidden = !globalThis.documentPictureInPicture; $('control-window').disabled = !recording || Boolean(controlWindow);
  syncControlWindow(); renderUndo();
}
// An export shows the edits it was made from. After a later change it can lack a cover, so it is not handed out until a new export or an undo.
function exportState() { return JSON.stringify({ ...edits, audio: $('export-audio').checked }); }
function renderExport() { const old = Boolean(output) && output.state !== exportState(); $('download-video').disabled = !output || old || Boolean(job); if (output) $('export-info').textContent = old ? 'Den exporterade videon är äldre än redigeringarna. Exportera igen för att ladda ned den.' : output.info; }
// A question stops the page, and with it the recording's limit and its saving to the cache.
function ask(question) { if (isRecording()) throw new Error('Stoppa eller avbryt inspelningen först.'); return confirm(question); }
function isRecording() { return job?.kind === 'capture' && job.session?.state === 'recording'; }
function clock(seconds) { return `${String(Math.floor(seconds / 60)).padStart(2, '0')}:${String(Math.floor(seconds % 60)).padStart(2, '0')}`; }
function seconds(time) { return `${time.toFixed(2).replace('.', ',')} s`; }
function markTime() { if (!isRecording()) return; const time = job.session.mark(); if (time === null) { status('Du har redan markerat 24 tidpunkter.'); return; } status(`Tidpunkt ${job.session.markers.length} markerad vid ${clock(time)}.`); controls(); }
// Document Picture-in-Picture floats above other programs, so the user can mark while showing another window.
async function openControlWindow() {
  if (controlWindow || !globalThis.documentPictureInPicture || !isRecording()) return;
  const pip = await documentPictureInPicture.requestWindow({ width: 300, height: 140 });
  if (!isRecording()) { pip.close(); return; }
  controlWindow = pip; const doc = pip.document, root = getComputedStyle(document.documentElement), token = name => root.getPropertyValue(name).trim(), body = getComputedStyle(document.body);
  doc.documentElement.lang = 'sv'; doc.title = 'ScreenPrompt'; Object.assign(doc.body.style, { margin: '0', padding: '12px', display: 'grid', gap: '10px', fontFamily: body.fontFamily, fontSize: '15px', background: token('--bg'), color: token('--text') });
  const time = doc.createElement('output'), count = doc.createElement('p'), row = doc.createElement('div');
  time.id = 'pip-clock'; time.setAttribute('aria-label', 'Inspelningstid'); Object.assign(time.style, { fontSize: '26px', fontWeight: '700', fontVariantNumeric: 'tabular-nums' }); count.id = 'pip-count'; Object.assign(count.style, { margin: '0', color: token('--muted') }); Object.assign(row.style, { display: 'flex', gap: '8px' });
  const button = (id, text, primary, action) => { const element = doc.createElement('button'); element.id = id; element.textContent = text; Object.assign(element.style, { flex: '1', minHeight: '40px', borderRadius: '6px', font: 'inherit', fontWeight: '600', cursor: 'pointer', border: `1px solid ${primary ? 'transparent' : token('--border')}`, background: primary ? token('--accent') : token('--surface'), color: primary ? token('--accent-text') : token('--text') }); element.addEventListener('click', action); return element; };
  row.append(button('pip-mark', 'Markera (M)', true, markTime), button('pip-stop', 'Stoppa', false, () => $('stop-recording').click())); doc.body.append(time, count, row);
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
controls();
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
// M types only in text fields and selects; on the time slider, a checkbox or a button it marks.
const TYPING = 'textarea, select, [contenteditable], input:not([type=range], [type=checkbox], [type=radio], [type=button], [type=submit], [type=reset], [type=file], [type=color])';
// Review keys press the same buttons, so a disabled button also turns its key off.
document.addEventListener('keydown', event => { if (event.key.toLowerCase() !== 'z' || !(event.ctrlKey || event.metaKey) || event.shiftKey || event.altKey || event.repeat || event.target.closest?.(TYPING) || $('undo-remove').hidden || $('undo-remove').disabled || annotation) return; event.preventDefault(); $('undo-remove').click(); });
const REVIEW_KEYS = new Map([['k', 'play-pause'], [',', 'step-back'], ['.', 'step-forward']]);
document.addEventListener('keydown', event => { const key = event.key.toLowerCase(); if ((key !== 'm' && !REVIEW_KEYS.has(key)) || event.repeat || event.ctrlKey || event.altKey || event.metaKey || event.target.closest?.(TYPING)) return; if (key === 'm' && isRecording()) { event.preventDefault(); markTime(); } else if (source && !job && !annotation && !openingImage) { event.preventDefault(); if (key === 'm') markPlayhead(); else $(REVIEW_KEYS.get(key)).click(); } });
$('stop-recording').addEventListener('click', () => { job?.session?.stop(); $('stop-recording').disabled = true; status('Avslutar inspelningen…'); });
async function acceptSource(result, label, signal, marks = [], filename = null) {
  const recorded = filename === null, at = video.currentTime; let url;
  try {
    const blob = await result.blob(); const metadata = await validateMediaBlob(blob, { signal, seconds: recorded ? Infinity : LIMITS.seconds }); if (signal?.aborted) throw new DOMException('Avbruten', 'AbortError');
    url = URL.createObjectURL(blob); endReview(); await loadVideo(video, url, signal); if (signal?.aborted) throw new DOMException('Avbruten', 'AbortError');
    const previous = source, type = result.type || metadata.type; source = { ...metadata, type, result, url, label, recorded, filename: filename ?? `ScreenPrompt-original-${++sourceIndex}.${extensionFor(type)}` }; url = undefined;
    replaceAllowed = null; if (previous) await releaseOwned(previous); if (recorded) await dropRescue();
    if (output) { await releaseOwned(output); output = null; }
    edits = { start: 0, end: source.duration, cuts: [], covers: [], crop: { ...FULL_FRAME } }; editing = null; fillCrop(FULL_FRAME); $('crop-drag').checked = false; $('trim-start').value = '0'; $('trim-end').value = String(floorDecimals(source.duration)); $('cut-start').value = '0'; $('cut-end').value = String(floorDecimals(Math.min(1, source.duration))); $('cover-start').value = '0'; $('cover-end').value = String(floorDecimals(source.duration));
    Object.assign(canvas, fitSize(source.width, source.height)); $('empty-stage').hidden = true; $('seek').max = source.duration; $('seek').value = '0';
    $('source-info').textContent = `${label} · ${source.duration.toFixed(2)} s · ${source.width} × ${source.height} · ${(source.size / 1024 ** 2).toFixed(1)} MiB · ${source.type}`;
    $('export-info').textContent = 'Exportera igen efter ändringar. Exporten sker i realtid.'; $('recording-clock').textContent = '00:00'; hasWork = true; renderEditLists(); markers = markerTimes(marks, source.duration); renderMarkers(); draw(); status(markers.length ? `Videon är klar att granska. Öppna en av ${markers.length} markerade tidpunkter för att ta bilden därifrån.` : 'Videon är klar att granska. Välj en källtid, redigera eller ta en bild.');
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
// A yes given after the browser's click window (about 5 s) cannot open the picker; the next click skips the question
// while the work is the same as when the user said yes. Edits, markers and undo are replaced, never changed in place.
let replaceAllowed = null;
const workState = () => ({ source, edits, markers, output, undo, rescue });
function sourceQuestion() { return source && (source.recorded || undo || hasSourceWork(edits, source.duration, markers, output)) ? replaceQuestion(source.recorded && !source.saved, Boolean(undo), Boolean(source.recorded && source.saved)) : null; }
const sameWork = (a, b) => Boolean(a && b) && Object.keys(a).every(key => a[key] === b[key]);
$('start-recording').addEventListener('click', () => {
  if (job) return;
  const question = rescue ? `Inspelningen som inte gick att öppna försvinner när nästa är klar. ${sourceQuestion() ?? 'Starta en ny inspelning?'}` : sourceQuestion();
  if (question && !sameWork(replaceAllowed, workState())) {
    if (!confirm(question)) { status(source ? 'Den öppna videon är kvar.' : 'Inspelningen är kvar.'); return; }
    if (navigator.userActivation?.isActive === false) { replaceAllowed = workState(); status('Välj Starta inspelning igen för att välja vad som ska spelas in.'); return; }
  }
  replaceAllowed = null;
  // Keep the browser picker in the user activation, before any async work.
  let displayPromise; try { displayPromise = navigator.mediaDevices.getDisplayMedia({ video: { width: { ideal: 1280 }, height: { ideal: 720 }, frameRate: { ideal: 20, max: 20 } }, audio: $('computer-audio').checked }); } catch (error) { report(error); return; }
  const session = new CaptureSession(store);
  void transact('capture', async current => {
    const result = await session.start({ displayPromise, microphone: $('microphone').checked, computerAudio: $('computer-audio').checked,
      onTick: elapsed => { $('recording-clock').textContent = clock(elapsed); syncControlWindow(); },
      onState: (state, details) => { controls(); const messages = { choosing: 'Välj skärm, fönster eller flik i webbläsarens dialog.', microphone: 'Väntar på mikrofonens tillåtelse…', recording: 'Inspelning pågår. Stoppa när du har visat det som behövs.', processing: 'Kontrollerar inspelningen…' }; if (messages[state]) status(messages[state]); if (state === 'recording') $('track-status').textContent = `Faktiska ljudspår: mikrofon ${details.microphone ? 'på' : 'av'}, datorljud ${details.computerAudio ? 'på' : details.requestedComputerAudio ? 'saknas från vald källa' : 'av'}. ${details.width} × ${details.height}, upp till 20 fps · ${details.type}`; }
    });
    await acceptSource(result, 'Inspelning', current.controller.signal, session.markers);
  }, session);
});
$('import-video').addEventListener('change', guard(async event => {
  const file = event.target.files[0]; event.target.value = ''; if (!file) return;
  // A recording exists only here until the user has saved the download from Ladda ned original.
  const question = sourceQuestion();
  if (question && !confirm(question)) { status('Den öppna videon är kvar.'); return; }
  await transact('import', async current => {
    status('Kontrollerar och läser videon…'); await validateMediaBlob(file, { signal: current.controller.signal });
    const signal = current.controller.signal;
    const sink = await abortable(signal, () => store.createSink({ type: file.type || 'video/webm' }), late => late.abort());
    try { for (let offset = 0; offset < file.size; offset += 4 * 1024 ** 2) await abortable(signal, () => sink.append(file.slice(offset, offset + 4 * 1024 ** 2))); const result = await abortable(signal, () => sink.close(), late => late.dispose()); await acceptSource(result, file.name, signal, [], file.name); $('track-status').textContent = 'Importerad video: befintliga ljudspår ingår som en mix. Separata mikrofon- och datorljudspår visas inte efter import.'; } catch (error) { const cleanup = sink.abort(); if (signal.aborted) cleanup.catch(() => {}); else await cleanup; throw error; }
  });
}));
function stopFrameLoop() { if (frameHandle !== undefined) video.cancelVideoFrameCallback?.(frameHandle); clearTimeout(frameTimer); frameHandle = undefined; frameTimer = undefined; }
function draw() { if (!source || video.readyState < 2) return; renderFrame(context, video, frameTime(video.currentTime, source.duration), edits.covers); drawCropFrame(); $('seek').value = video.currentTime; $('timecode').textContent = `${video.currentTime.toFixed(2).replace('.', ',')} / ${source.duration.toFixed(2).replace('.', ',')} s`; }
async function playFrames(_, metadata) { if (video.paused || !source || previewSeeking === previewEpoch) return; const epoch = previewEpoch, ranges = keepIntervals(source.duration, edits), time = metadata?.mediaTime ?? video.currentTime, range = ranges.find(r => time >= r.start && time < r.end); if (!range) { const next = ranges.find(r => r.start > time); if (!next) { pause(); draw(); return; } previewSeeking = epoch; video.pause(); stopFrameLoop(); try { await seekReview(next.start); if (previewEpoch !== epoch || job) return; await video.play(); } catch (error) { if (previewEpoch !== epoch) return; report(error); pause(); } finally { if (previewSeeking === epoch) previewSeeking = null; } } if (previewEpoch !== epoch || job) return; if (performance.now() - previewDrawTime >= 48) { draw(); previewDrawTime = performance.now(); } if (!video.paused) { if (video.requestVideoFrameCallback) frameHandle = video.requestVideoFrameCallback(playFrames); else frameTimer = setTimeout(playFrames, 50); } }
function pause() { previewEpoch++; video.pause(); stopFrameLoop(); $('play-pause').textContent = 'Spela'; }
// While playback jumps past a cut the video is paused for a moment, but the button says Pausa and must pause.
// A step or seek during Play's awaits pauses and changes the epoch. Chromium can still resolve play() then, so Play stops there.
$('play-pause').addEventListener('click', guard(async () => { if (video.paused && previewSeeking !== previewEpoch) { const epoch = previewEpoch, ranges = keepIntervals(source.duration, edits); if (!ranges.some(r => video.currentTime >= r.start && video.currentTime < r.end)) await seekReview(ranges.find(r => r.start > video.currentTime)?.start ?? ranges[0].start); if (epoch !== previewEpoch) return; try { await video.play(); } catch (error) { if (epoch !== previewEpoch) return; throw error; } if (epoch !== previewEpoch) return; $('play-pause').textContent = 'Pausa'; void playFrames(); } else { pause(); draw(); } }));
video.addEventListener('ended', () => { pause(); draw(); });
video.addEventListener('seeked', () => { if (video.paused) draw(); });
$('seek').addEventListener('input', guard(async () => { pause(); await seekReview(Number($('seek').value)); draw(); }));
// A step pauses and moves the playhead 0,1 s in source time, inside the decoded file like a marker.
for (const [id, delta] of [['step-back', -.1], ['step-forward', .1]]) $(id).addEventListener('click', guard(async () => { if (!source) return; pause(); const now = video.currentTime, next = Math.min(Math.max(0, now + delta), Math.max(0, source.duration - .05)); if (delta > 0 && next < now) return; await seekReview(next); draw(); }));
function readNum(id) { return Number($(id).value); }
function changedEdits(candidate) { validateEdits(source.duration, candidate); edits = candidate; editing = null; hasWork = true; renderEditLists(); draw(); status('Ändringen syns i granskningen. Exportera videon för att ta med den.'); }
$('apply-trim').addEventListener('click', guard(() => { changedEdits({ ...edits, start: readNum('trim-start'), end: readNum('trim-end') }); }));
$('add-cut').addEventListener('click', guard(() => { const index = editingIndex('cuts'); if (index < 0 && edits.cuts.length >= 64) throw new Error('Du kan lägga till högst 64 mittklipp.'); const cut = interval(readNum('cut-start'), readNum('cut-end'), source.duration); changedEdits({ ...edits, cuts: placed(edits.cuts, index, cut) }); }));
// Nu fills a time field with the playhead, which is source time like every edit.
document.querySelectorAll('[data-now]').forEach(button => button.addEventListener('click', guard(() => { if (!source) return; const time = floorDecimals(video.currentTime); $(button.dataset.now).value = String(time); status(`${button.getAttribute('aria-label').slice(4)} är satt till ${String(time).replace('.', ',')} s.`); })));
$('add-cover').addEventListener('click', guard(() => { const index = editingIndex('covers'); if (index < 0 && edits.covers.length >= 64) throw new Error('Du kan lägga till högst 64 övertäckningar.'); const cover = { ...interval(readNum('cover-start'), readNum('cover-end'), source.duration), ...normalizedRect(Object.fromEntries(['x', 'y', 'width', 'height'].map(k => [k, readNum(`cover-${k}`)]))), ...coverStyle({ kind: $('cover-kind').value, color: $('cover-color').value }) }; changedEdits({ ...edits, covers: placed(edits.covers, index, cover) }); }));
$('cover-kind').addEventListener('change', () => { $('cover-color').closest('label').hidden = $('cover-kind').value !== 'frame'; editButtons(); });
// Ändra loads a cut or a cover into the add fields; the add button then saves it in its place.
function editingIndex(field) { return editing?.field === field ? editing.index : -1; }
function placed(list, index, item) { return index < 0 ? [...list, item] : list.map((old, i) => i === index ? item : old); }
function editButtons() { const frame = $('cover-kind').value === 'frame', cut = editingIndex('cuts'), cover = editingIndex('covers'); $('add-cut').textContent = cut < 0 ? 'Ta bort mittavsnitt' : `Spara klipp ${cut + 1}`; $('add-cover').textContent = cover < 0 ? (frame ? 'Lägg till ram' : 'Lägg till svart ruta') : `Spara ${frame ? 'ram' : 'svart ruta'} ${cover + 1}`; }
function startEditing(field, index, name) {
  const item = edits[field][index], prefix = field === 'cuts' ? 'cut' : 'cover'; editing = { field, index };
  if (field === 'covers') { $('cover-kind').value = item.kind; if (item.kind === 'frame') $('cover-color').value = item.color; $('cover-color').closest('label').hidden = item.kind !== 'frame'; for (const key of ['x', 'y', 'width', 'height']) $(`cover-${key}`).value = String(item[key]); }
  $(`${prefix}-start`).value = String(item.start); $(`${prefix}-end`).value = String(item.end); $(`${prefix}-start`).closest('details').open = true; renderEditLists(); $(`${prefix}-start`).focus();
  status(`Värdena för ${name} är ifyllda. Ändra dem och välj ${$(`add-${prefix}`).textContent}.`);
}
function stopEditing(field, index, name) { editing = null; renderEditLists(); $(field === 'cuts' ? 'cut-list' : 'cover-list').children[index]?.querySelector('button')?.focus(); status(`Ändringen av ${name} är avbruten.`); }
function renderEditLists() {
  const kept = source ? keepIntervals(source.duration, edits) : []; $('keep-info').textContent = source ? `Exporten behåller ${seconds(kept.reduce((sum, r) => sum + r.end - r.start, 0))} av ${seconds(source.duration)}, i ${kept.length} avsnitt.` : '';
  const size = source ? cropSize(source, edits.crop) : null; $('crop-info').textContent = !size ? 'Hela bilden exporteras.' : isFullFrame(edits.crop) ? `Hela bilden exporteras · ${size.width} × ${size.height} px.` : `Beskuren till ${size.width} × ${size.height} px. Exporten och nya bilder visar bara området.`;
  for (const [field, id, label] of [['cuts', 'cut-list', () => 'Klipp'], ['covers', 'cover-list', item => item.kind === 'frame' ? 'Ram' : 'Svart ruta']]) { const list = $(id); list.replaceChildren(); edits[field].forEach((item, index) => { const li = document.createElement('li'), text = document.createElement('span'), button = document.createElement('button'); const name = label(item); text.textContent = `${name} ${index + 1}: ${item.start.toFixed(2).replace('.', ',')}–${seconds(item.end)}`; button.textContent = 'Ta bort'; button.dataset.source = ''; button.disabled = Boolean(job); button.setAttribute('aria-label', `Ta bort ${name.toLowerCase()} ${index + 1}`); button.addEventListener('click', guard(() => removeItem(`${name.toLowerCase()} ${index + 1}`, id, index, () => changedEdits({ ...edits, [field]: edits[field].filter((_, i) => i !== index) }))));
    const change = document.createElement('button'), active = editingIndex(field) === index, itemName = `${name.toLowerCase()} ${index + 1}`; change.textContent = active ? 'Avbryt' : 'Ändra'; change.dataset.source = ''; change.disabled = Boolean(job); change.setAttribute('aria-label', active ? `Avbryt ändring av ${itemName}` : `Ändra ${itemName}`); change.addEventListener('click', guard(() => active ? stopEditing(field, index, itemName) : startEditing(field, index, itemName)));
    li.append(text, change, button); list.append(li); }); }
  editButtons(); renderUndo(); renderExport();
}
const CROP_KEYS = ['x', 'y', 'width', 'height'];
function fillCrop(crop) { for (const key of CROP_KEYS) $(`crop-${key}`).value = String(crop[key]); }
$('apply-crop').addEventListener('click', guard(() => { changedEdits({ ...edits, crop: cropRect(Object.fromEntries(CROP_KEYS.map(k => [k, readNum(`crop-${k}`)]))) }); $('crop-drag').checked = false; }));
$('clear-crop').addEventListener('click', guard(() => { fillCrop(FULL_FRAME); changedEdits({ ...edits, crop: { ...FULL_FRAME } }); }));
// The review canvas keeps the whole frame so the crop can be adjusted; the area outside it is dimmed.
function drawCropFrame() {
  if (isFullFrame(edits.crop)) return; const { width, height } = canvas, c = edits.crop, x = c.x * width, y = c.y * height, w = c.width * width, h = c.height * height;
  context.save(); context.fillStyle = 'rgba(0, 0, 0, .6)'; context.fillRect(0, 0, width, y); context.fillRect(0, y + h, width, height - y - h); context.fillRect(0, y, x, h); context.fillRect(x + w, y, width - x - w, h);
  context.strokeStyle = '#fff'; context.lineWidth = Math.max(2, width / 400); context.setLineDash([8, 6]); context.strokeRect(x, y, w, h); context.restore();
}
async function croppedFrame() { const still = document.createElement('canvas'); Object.assign(still, cropSize(source, edits.crop)); try { renderFrame(still.getContext('2d', { alpha: false }), video, frameTime(video.currentTime, source.duration), edits.covers, edits.crop); return await createImageBitmap(still); } finally { still.width = still.height = 1; } }
function relativePoint(event, target) { const bounds = target.getBoundingClientRect(), scale = Math.min(bounds.width / target.width, bounds.height / target.height), width = target.width * scale, height = target.height * scale, left = bounds.left + (bounds.width - width) / 2, top = bounds.top + (bounds.height - height) / 2; return { x: Math.max(0, Math.min(1, (event.clientX - left) / width)), y: Math.max(0, Math.min(1, (event.clientY - top) / height)) }; }
let coverStart;
canvas.addEventListener('pointerdown', event => { if (!source || job || event.button !== 0) return; pause(); coverStart = { ...relativePoint(event, canvas), clientX: event.clientX, clientY: event.clientY }; canvas.setPointerCapture(event.pointerId); });
canvas.addEventListener('pointerup', event => { if (!coverStart) return; const end = relativePoint(event, canvas), start = coverStart; coverStart = null;
  // A click only pauses, and a flat drag is no rectangle: neither may replace the values of a cover that is being changed.
  const wide = Math.abs(event.clientX - start.clientX) >= 4, high = Math.abs(event.clientY - start.clientY) >= 4; if (!wide || !high) { if (wide || high) status('Rutan blev för smal och ändrade inget. Dra över en större yta.'); return; }
  const values = { x: Math.min(start.x, end.x), y: Math.min(start.y, end.y), width: Math.max(.001, Math.abs(start.x - end.x)), height: Math.max(.001, Math.abs(start.y - end.y)) }; if ($('crop-drag').checked) { fillCrop(cropFieldRect(values)); $('apply-crop').focus(); status('Beskärningens område är ifyllt. Välj Använd beskärning.'); return; } for (const [key, value] of Object.entries(coverFieldRect(values))) $(`cover-${key}`).value = String(value); $('cover-start').closest('details').open = true; $('add-cover').focus(); status(`Rutans position är ifylld. Ange tiderna och välj ${$('add-cover').textContent}.`); });
canvas.addEventListener('pointercancel', () => { coverStart = null; });
function download(blob, filename) { let entry = [...downloadUrls.values()].find(item => item.filename === filename && item.blob === blob); if (!entry) { if (downloadUrls.size >= 16 || [...downloadUrls.values()].reduce((sum, item) => sum + item.blob.size, 0) + blob.size > LIMITS.fileBytes) throw new Error('Vänta tills de pågående nedladdningarna har frigjorts och försök igen.'); const url = URL.createObjectURL(blob); const timer = setTimeout(() => { URL.revokeObjectURL(url); downloadUrls.delete(url); }, 30000); entry = { url, timer, blob, filename }; downloadUrls.set(url, entry); } const link = document.createElement('a'); link.href = entry.url; link.download = filename; document.body.append(link); link.click(); link.remove(); }
$('export-video').addEventListener('click', guard(() => transact('export', async current => {
  const snapshot = structuredClone({ ...edits, audio: $('export-audio').checked }), state = exportState(); $('export-progress').hidden = false; $('export-progress').value = 0; status('Exporterar redigerad video i realtid…'); renderEditLists();
  try { const result = await runExport({ source, snapshot, store, signal: current.controller.signal, onProgress: progress => { $('export-progress').value = progress; }, onHidden: hidden => status(hidden ? 'Exporten är pausad. Visa ScreenPrompt-fliken för att fortsätta.' : 'Exporterar redigerad video i realtid…') }); let url; try { const blob = await result.blob(); await validateMediaBlob(blob, { signal: current.controller.signal, seconds: Infinity }); checkAbort(current.controller.signal); url = URL.createObjectURL(blob); } catch (error) { await result.dispose(); throw error; } const previous = output; output = { result, url, state, filename: `ScreenPrompt-redigerad-${++exportIndex}.${extensionFor(result.type)}`, info: `Redigerad video klar · ${(result.size / 1024 ** 2).toFixed(1)} MiB · ${result.type}. Senare ändringar kräver ny export.` }; if (previous) await releaseOwned(previous); status('Den redigerade videon är klar. Ladda ned den separat.'); } finally { $('export-progress').hidden = true; }
})));
$('export-audio').addEventListener('change', renderExport);
$('download-video').addEventListener('click', guard(async () => { if (!output || output.state !== exportState()) return; download(await output.result.blob(), output.filename); status('Videons nedladdning har startats.'); }));
// The original is the accepted source file itself: no trim, cover, crop or re-encoding.
$('download-original').addEventListener('click', guard(async () => { if (!source) return; download(await source.result.blob(), source.filename); source.saved = true; status('Originalets nedladdning har startats. Filen innehåller inga redigeringar.'); }));
function closeAnnotation() { if (!$('annotation-dialog').open) return; $('annotation-dialog').close(); }
// Stäng and Esc ask before visible marks are lost; Behåll bilden, Rensa and pagehide close without a question.
let savingAnnotation = false;
function leaveAnnotation() {
  if (!annotation || savingAnnotation) return; const question = discardQuestion(annotation.cursor);
  if (question && !confirm(question)) { $('annotation-status').textContent = 'Bilden är kvar. Välj Behåll bilden för att lägga den i ditt bildurval.'; return; }
  closeAnnotation(); if (question) status('Bilden stängdes utan att behållas. Ditt bildurval är oförändrat.');
}
$('close-annotation').addEventListener('click', leaveAnnotation);
// Esc is caught on keydown: Chrome lets a page stop a cancel only once per user activation, so a second Esc after No would close anyway.
document.addEventListener('keydown', event => { if (event.key !== 'Escape' || !$('annotation-dialog').open || !annotation?.cursor) return; event.preventDefault(); if (!event.repeat) leaveAnnotation(); }, true);
$('annotation-dialog').addEventListener('keydown', event => {
  if (event.key !== 'Tab' || event.ctrlKey || event.altKey || event.metaKey) return;
  const targets = [...event.currentTarget.querySelectorAll('button:not(:disabled), input:not(:disabled), select:not(:disabled), textarea:not(:disabled), summary')].filter(element => element.getClientRects().length);
  const first = targets[0], last = targets.at(-1);
  if (event.shiftKey && (document.activeElement === first || document.activeElement === event.currentTarget)) { event.preventDefault(); last?.focus(); }
  else if (!event.shiftKey && document.activeElement === last) { event.preventDefault(); first?.focus(); }
});
$('annotation-dialog').addEventListener('cancel', event => { if (savingAnnotation) { if (event.cancelable) event.preventDefault(); return; } const marks = annotation?.cursor; if (!marks) return; if (!event.cancelable) { status(`Bilden stängdes utan att behållas. ${marks} ${marks === 1 ? 'markering' : 'markeringar'} gick förlorade.`); return; } event.preventDefault(); leaveAnnotation(); });
$('annotation-dialog').addEventListener('close', () => { pendingDraw = null; annotation?.dispose(); annotation = null; $('annotation-canvas').width = 1; $('annotation-canvas').height = 1; controls(); });
// The seek waits for a jump in progress and gives the picture that belongs to the playhead, so its covers are the right ones.
async function openFrame() { if (openingImage || annotation) return; if (model.images.length >= LIMITS.images) throw new Error('Du har redan tolv bilder. Ta bort en bild först.'); openingImage = true; controls(); pause(); draw(); const epoch = previewEpoch; let base; try { await seekReview(video.currentTime, true); if (!source || previewEpoch !== epoch || job) return; annotationTime = video.currentTime; base = await croppedFrame(); if (!source || previewEpoch !== epoch || job) { base.close(); return; } const target = $('annotation-canvas'); target.width = base.width; target.height = base.height; annotation = new AnnotationModel(base, target); annotation.render(); $('annotation-status').textContent = 'Dra i bilden eller använd positionsfälten.'; annotationCount(); $('annotation-dialog').showModal(); } finally { openingImage = false; controls(); } }
$('capture-frame').addEventListener('click', guard(openFrame));
// Renders the current time exactly as an exported frame (crop, covers and frames) plus a 200 px thumbnail.
async function stillImage() {
  const still = document.createElement('canvas'), thumbnail = document.createElement('canvas'); Object.assign(still, cropSize(source, edits.crop));
  try { renderFrame(still.getContext('2d', { alpha: false }), video, frameTime(video.currentTime, source.duration), edits.covers, edits.crop); thumbnail.width = 200; thumbnail.height = Math.round(200 * still.height / still.width); thumbnail.getContext('2d').drawImage(still, 0, 0, thumbnail.width, thumbnail.height); const [blob, thumbnailBlob] = await Promise.all([canvasBlob(still), canvasBlob(thumbnail)]); return { blob, thumbnailUrl: URL.createObjectURL(thumbnailBlob) }; }
  finally { still.width = still.height = thumbnail.width = thumbnail.height = 1; }
}
async function captureMarkers() {
  if (openingImage || annotation) return; const free = LIMITS.images - model.images.length; if (free <= 0) throw new Error('Du har redan tolv bilder. Ta bort en bild först.');
  openingImage = true; controls(); pause(); const epoch = previewEpoch, owner = source, total = markers.length; let added = 0;
  // Play does not change the epoch, so playback is checked before every seek as well as after it.
  const stopped = () => source !== owner || previewEpoch !== epoch || job || !video.paused;
  try { for (const time of markers.slice(0, free)) { if (stopped()) break; await seekReview(time, true); if (stopped()) break; draw(); const at = video.currentTime, image = await stillImage(); if (source !== owner || previewEpoch !== epoch) { URL.revokeObjectURL(image.thumbnailUrl); break; } model.addImage({ ...image, time: at }); added++; } }
  finally { openingImage = false; controls(); if (added && model.images.length) { hasWork = true; renderImages(); } }
  if (source !== owner) return;
  status(added === total ? `${added} bilder från de markerade tidpunkterna är valda för promptpaketet.` : added === free ? `${added} av ${total} tidpunkter blev bilder. Du kan behålla högst tolv bilder.` : `Serien avbröts efter ${added} av ${total} tidpunkter. De tagna bilderna finns kvar.`);
}
$('capture-markers').addEventListener('click', guard(captureMarkers));
// Marks from review join the marks from the recording, so the image series and the edits file cover both.
function markPlayhead() {
  if (!source || job || annotation || openingImage) return; if (markers.length >= LIMITS.markers) { status('Du har redan markerat 24 tidpunkter.'); return; }
  const next = markerTimes([...markers, video.currentTime], source.duration), added = next.find(time => !markers.includes(time));
  if (next.length === markers.length || added === undefined) { status('Det finns redan en tidpunkt inom 0,25 s.'); return; }
  markers = next; hasWork = true; renderMarkers(); status(`Tidpunkt ${next.indexOf(added) + 1} markerad vid ${seconds(added)}.`);
}
$('mark-playhead').addEventListener('click', guard(markPlayhead));
$('undo-remove').addEventListener('click', guard(undoRemove));
function renderMarkers() {
  $('marker-section').hidden = !markers.length; $('marker-count').textContent = `${markers.length} / ${LIMITS.markers}`; $('marker-list').replaceChildren();
  markers.forEach((time, i) => { const li = document.createElement('li'), text = document.createElement('span'), open = imageButton('Öppna bild', `Öppna bild vid tidpunkt ${i + 1}, ${seconds(time)}`, async () => { if (model.images.length >= LIMITS.images) throw new Error('Du har redan tolv bilder. Ta bort en bild först.'); pause(); await seekReview(time); draw(); await openFrame(); }), go = imageButton('Gå till', `Gå till tidpunkt ${i + 1}, ${seconds(time)}`, async () => { if (openingImage) return; pause(); await seekReview(time); draw(); status(`Spelhuvudet står vid tidpunkt ${i + 1}, ${seconds(time)}.`); }), move = imageButton('Flytta hit', `Flytta hit: tidpunkt ${i + 1} till spelhuvudet`, () => moveMarker(i)), remove = imageButton('Ta bort', `Ta bort tidpunkt ${i + 1}`, () => removeItem(`tidpunkt ${i + 1}`, 'marker-list', i, () => { markers = markers.filter((_, index) => index !== i); renderMarkers(); })); text.textContent = `Tidpunkt ${i + 1}: ${seconds(time)}`; for (const button of [go, move, open, remove]) { button.dataset.source = ''; button.disabled = !source || Boolean(job); } li.append(text, go, move, open, remove); $('marker-list').append(li); }); renderUndo();
}
function annotationCount() { $('annotation-count').textContent = `${annotation?.cursor ?? 0} / 64`; $('annotation-undo').disabled = !annotation?.cursor; $('annotation-redo').disabled = !annotation || annotation.cursor >= annotation.actions.length; }
function actionFrom(points) { return { tool: $('annotation-tool').value, color: $('annotation-color').value, size: readNum('annotation-size'), text: $('annotation-text').value, points }; }
function annotationError(error) { $('annotation-status').textContent = error.message; }
function addAnnotation(points) { try { annotation.add(actionFrom(points)); annotationCount(); $('annotation-status').textContent = 'Markeringen är tillagd.'; } catch (error) { annotationError(error); } }
$('annotation-add').addEventListener('click', () => addAnnotation([{ x: readNum('annotation-x'), y: readNum('annotation-y') }, { x: readNum('annotation-end-x'), y: readNum('annotation-end-y') }]));
$('annotation-undo').addEventListener('click', () => { annotation?.undo(); annotationCount(); }); $('annotation-redo').addEventListener('click', () => { annotation?.redo(); annotationCount(); });
const annotationCanvas = $('annotation-canvas');
annotationCanvas.addEventListener('pointerdown', event => { if (!annotation) return; pendingDraw = [relativePoint(event, annotationCanvas)]; annotationCanvas.setPointerCapture(event.pointerId); });
annotationCanvas.addEventListener('pointermove', event => { if (!pendingDraw) return; const p = relativePoint(event, annotationCanvas); if ($('annotation-tool').value === 'pen') { if (pendingDraw.length < LIMITS.points) pendingDraw.push(p); } else pendingDraw[1] = p; try { annotation.render(actionFrom(pendingDraw)); } catch (error) { annotationError(error); } });
annotationCanvas.addEventListener('pointerup', event => { if (!pendingDraw) return; const points = pendingDraw; pendingDraw = null; if (points.length < LIMITS.points) points.push(relativePoint(event, annotationCanvas)); addAnnotation(points); });
annotationCanvas.addEventListener('pointercancel', () => { pendingDraw = null; annotation?.render(); });
$('save-annotation').addEventListener('click', guard(async () => { if (!annotation || savingAnnotation) return; savingAnnotation = true; try { const blob = await annotation.flatten(); const thumbnail = document.createElement('canvas'); thumbnail.width = 200; thumbnail.height = Math.round(200 * annotationCanvas.height / annotationCanvas.width); thumbnail.getContext('2d').drawImage(annotationCanvas, 0, 0, thumbnail.width, thumbnail.height); const thumbnailBlob = await canvasBlob(thumbnail); model.addImage({ blob, thumbnailUrl: URL.createObjectURL(thumbnailBlob), time: annotationTime }); hasWork = true; renderImages(); closeAnnotation(); status('Den utplattade bilden är vald för promptpaketet.'); } finally { savingAnnotation = false; } }));
// An image removal keeps the image object, so its thumbnail URL lives until the undo ends.
function undoState() { return { edits, markers, images: model.revision }; }
function dropUndo() { if (undo?.image) URL.revokeObjectURL(undo.image.thumbnailUrl); undo = null; }
function removeItem(name, listId, index, remove, image = null) {
  dropUndo(); const before = { edits, markers }; remove(); undo = { name, listId, index, before, image, after: undoState() }; renderUndo();
  const removed = `${name[0].toUpperCase()}${name.slice(1)} togs bort.`; if ($('undo-remove').disabled) { status(removed); return; }
  $('undo-remove').focus(); status(`${removed} Tryck på Ångra eller Ctrl+Z om det var fel.`);
}
function renderUndo() {
  const now = undoState(); if (undo && (undo.after.edits !== now.edits || undo.after.markers !== now.markers || undo.after.images !== now.images)) dropUndo(); const button = $('undo-remove');
  button.hidden = !undo; button.disabled = !undo || Boolean(job) || openingImage; button.setAttribute('aria-label', undo ? `Ångra borttagning av ${undo.name}` : 'Ångra borttagning');
}
function undoRemove() {
  renderUndo(); if (!undo || job || annotation || openingImage) return; const { name, listId, index, before, image } = undo;
  if (image) { model.restore(image, index); undo = null; hasWork = true; renderImages(); }
  else { undo = null; if (edits !== before.edits) editing = null; edits = before.edits; markers = before.markers; hasWork = true; renderEditLists(); renderMarkers(); draw(); }
  const buttons = $(listId).children[index]?.querySelectorAll('button'); buttons?.[buttons.length - 1]?.focus(); status(`${name[0].toUpperCase()}${name.slice(1)} är tillbaka.`);
}
function moveMarker(index) {
  if (!source || job || annotation || openingImage) return; const moved = moveMarkerTime(markers, index, video.currentTime, source.duration);
  if (!moved) { status('Det finns redan en tidpunkt inom 0,25 s.'); return; }
  markers = moved.markers; hasWork = true; renderMarkers(); $('marker-list').children[moved.index]?.querySelectorAll('button')[1]?.focus(); status(`Tidpunkt ${moved.index + 1} flyttad till ${seconds(markers[moved.index])}.`);
}
// Upp and Ned keep focus on the moved image; at the first or last place focus goes to the other direction.
function moveImage(image, direction) {
  const place = model.move(image.id, direction); if (place < 0) return;
  hasWork = true; renderImages(); const [up, down] = $('image-list').children[place].querySelectorAll('button'), ahead = direction < 0 ? up : down;
  (ahead.disabled ? (direction < 0 ? down : up) : ahead).focus(); status(`Bild ${place - direction + 1} flyttad till plats ${place + 1}.`);
}
function imageButton(text, label, action) { const button = document.createElement('button'); button.textContent = text; button.setAttribute('aria-label', label); button.addEventListener('click', guard(action)); return button; }
function renderImages() {
  $('image-list').replaceChildren(); $('image-count').textContent = `${model.images.length} / ${LIMITS.images}`; $('image-empty').hidden = Boolean(model.images.length);
  model.images.forEach((image, i) => { const name = imageFilename(i + 1, image.time), li = document.createElement('li'), img = document.createElement('img'), content = document.createElement('div'), label = document.createElement('label'), checkbox = document.createElement('input'), actions = document.createElement('div'); img.src = image.thumbnailUrl; img.width = 100; img.height = 56; img.alt = `Bild ${i + 1} vid ${seconds(image.time)}`; img.loading = 'lazy'; checkbox.type = 'checkbox'; checkbox.checked = image.selected; checkbox.addEventListener('change', () => { image.selected = checkbox.checked; hasWork = true; controls(); }); label.append(checkbox, ` Bild ${i + 1} · ${seconds(image.time)}`); const up = imageButton('Upp', `Flytta bild ${i + 1} uppåt`, () => moveImage(image, -1)), down = imageButton('Ned', `Flytta bild ${i + 1} nedåt`, () => moveImage(image, 1)); up.disabled = i === 0; down.disabled = i === model.images.length - 1; actions.className = 'image-actions'; actions.append(up, down, imageButton('Kopiera', `Kopiera bild ${i + 1} som PNG`, async () => { try { if (!navigator.clipboard?.write || !globalThis.ClipboardItem) throw new Error('PNG-urklipp saknas.'); await navigator.clipboard.write([new ClipboardItem({ 'image/png': image.blob })]); status(`Bild ${i + 1} är kopierad som PNG. Kontrollera inklistringen i mottagarappen.`); } catch { download(image.blob, name); status(`PNG-urklipp kunde inte användas. Bild ${i + 1} laddas ned i stället.`); } }), imageButton('PNG', `PNG: ladda ned bild ${i + 1}`, () => { download(image.blob, name); status(`Bild ${i + 1} laddas ned som ${name}.`); }), imageButton('Ta bort', `Ta bort bild ${i + 1}`, () => removeItem(`bild ${i + 1}`, 'image-list', i, () => { model.remove(image.id); renderImages(); }, image))); content.append(label, actions); li.append(img, content); $('image-list').append(li); }); controls();
}
// Bevarat original has no undo, so another text replaces it only after a yes.
function originalAtRisk(text) { return Boolean(model.original.trim()) && text !== model.original; }
$('commit-original').addEventListener('click', guard(() => { const text = $('original-input').value; if (!text.trim()) { status('Skriv eller klistra in originalunderlaget först.'); $('original-input').focus(); return; } if (originalAtRisk(text) && !ask('Ersätt det bevarade originalunderlaget? Den tidigare texten försvinner.')) { status('Det bevarade originalunderlaget är oförändrat.'); return; } model.commit(text); $('original-text').value = model.original; $('original-details').open = true; hasWork = true; status('Originalunderlaget är bevarat. Skapa ett utkast eller redigera ditt befintliga utkast.'); }));
$('generate-draft').addEventListener('click', guard(() => { const current = $('prompt-draft').value, typed = $('original-input').value, original = typed.trim() ? typed : model.original; if (!original.trim()) { status('Skriv eller klistra in originalunderlaget först.'); $('original-input').focus(); return; } const lost = originalAtRisk(original), question = current && current !== original && current !== model.original ? `Ersätt ditt nuvarande utkast med originalunderlaget?${lost ? ' Den tidigare bevarade texten försvinner också.' : ''}` : lost ? 'Ersätt det bevarade originalunderlaget? Den tidigare texten försvinner.' : null; if (question && !ask(question)) { status('Utkastet och det bevarade originalunderlaget är oförändrade.'); return; } if (original !== model.original) { model.commit(original); $('original-text').value = model.original; } $('prompt-draft').value = model.generate(); controls(); hasWork = true; $('prompt-draft').focus(); status('Utkastet innehåller originalunderlaget. Redigera det innan du kopierar.'); }));
$('prompt-draft').addEventListener('input', guard(() => { hasWork = true; controls(); model.setDraft($('prompt-draft').value); }));
$('original-input').addEventListener('input', () => { hasWork = true; });
$('copy-prompt').addEventListener('click', guard(async () => { $('clipboard-status').textContent = ''; model.setDraft($('prompt-draft').value); try { if (!navigator.clipboard?.writeText) throw new Error('Texturklipp saknas.'); await navigator.clipboard.writeText(model.draft); $('clipboard-status').textContent = 'Ditt aktuella promptutkast är kopierat.'; } catch { $('prompt-draft').focus(); $('prompt-draft').select(); $('clipboard-status').textContent = 'Urklipp nekades. Utkastet är markerat; använd Ctrl+C eller kopiera via menyn.'; } }));
$('download-package').addEventListener('click', guard(() => transact('package', async current => { if ([...downloadUrls.values()].some(item => item.filename === 'ScreenPrompt-promptpaket.zip')) throw new Error('Det senaste promptpaketets nedladdning pågår. Vänta högst 30 sekunder innan du skapar ett nytt.'); model.setDraft($('prompt-draft').value); const selected = model.selected().map(image => ({ blob: image.blob })), draft = model.draft; const blob = await promptZip(draft, selected); if (current.controller.signal.aborted) throw new DOMException('Avbruten', 'AbortError'); download(blob, 'ScreenPrompt-promptpaket.zip'); status(`Promptpaketet innehåller aktuellt utkast och ${selected.length} valda PNG-bilder.`); })));
async function reset() {
  if (job) { const pending = job.done; cancelJob(); await pending?.catch(() => {}); }
  pause(); closeAnnotation(); endReview(); releaseVideo(video);
  replaceAllowed = null; await dropRescue(); if (source) { await releaseOwned(source); source = null; }
  if (output) { await releaseOwned(output); output = null; }
  for (const [url, entry] of downloadUrls) { clearTimeout(entry.timer); URL.revokeObjectURL(url); } downloadUrls.clear(); dropUndo(); model.images.forEach(image => URL.revokeObjectURL(image.thumbnailUrl)); model.images = []; model.original = ''; model.draft = ''; for (const id of ['original-input', 'original-text', 'prompt-draft']) $(id).value = ''; edits = { start: 0, end: 0, cuts: [], covers: [], crop: { ...FULL_FRAME } }; editing = null; markers = []; renderEditLists(); renderMarkers(); renderImages(); canvas.width = canvas.height = 1; $('empty-stage').hidden = false; $('source-info').textContent = 'Ingen video vald.'; $('export-info').textContent = 'Videoexport sker i realtid. Under exporten pausas granskningen.'; $('track-status').textContent = 'Inga ljudspår har spelats in.'; $('recording-clock').textContent = '00:00'; $('timecode').textContent = '0,00 / 0,00 s'; $('seek').value = '0'; $('seek').max = '0'; $('clipboard-status').textContent = ''; hasWork = false; controls(); status('Arbetsytan är rensad.');
}
$('reset-work').addEventListener('click', guard(async () => { if ((hasWork || job || source) && !ask('Rensa allt arbete? Videon, bilderna, redigeringarna och texten försvinner.')) { status('Arbetsytan är oförändrad.'); return; } await reset(); }));
// Saving writes times and rectangles only; opening checks the file against the loaded video before anything changes.
$('save-edits').addEventListener('click', guard(() => { if (!source) return; download(new Blob([editsDocument(source, edits, markers)], { type: 'application/json' }), `${source.filename.replace(/\.[^.]+$/, '')}-redigeringar-${++editsIndex}.json`); status('Redigeringarna laddas ned som JSON. Öppna samma video först när du vill fortsätta.'); }));
$('open-edits').addEventListener('change', guard(async event => {
  const file = event.target.files[0], owner = source; event.target.value = ''; if (!file || !owner) return;
  if (file.size > 256 * 1024) throw new Error('Filen med redigeringar får vara högst 256 KiB.');
  let text; try { text = await file.text(); } catch { throw new Error('Filen kunde inte läsas. Välj den igen.'); } if (source !== owner || job || openingImage) { status('Videon byttes, ett jobb startade eller bilder togs medan filen lästes. Redigeringarna är oförändrade.'); return; } const opened = readEditsDocument(text, source), count = (n, one, many) => `${n} ${n === 1 ? one : many}`;
  const replaces = edits.cuts.length || edits.covers.length || markers.length || edits.start > 0 || edits.end < floorDecimals(source.duration) || edits.crop.width < 1 || edits.crop.height < 1;
  if (replaces && !confirm('Ersätt dina nuvarande redigeringar med filens? Trimning, klipp, övertäckningar, beskärning och tidpunkter byts ut.')) { status('Redigeringarna är oförändrade.'); return; }
  changedEdits(opened.edits); markers = opened.markers; renderMarkers(); $('trim-start').value = String(opened.edits.start); $('trim-end').value = String(opened.edits.end); fillCrop(opened.edits.crop);
  status(`Redigeringarna är öppnade: ${count(opened.edits.cuts.length, 'mittklipp', 'mittklipp')}, ${count(opened.edits.covers.length, 'övertäckning', 'övertäckningar')} och ${count(opened.markers.length, 'tidpunkt', 'tidpunkter')}.`);
}));
addEventListener('beforeunload', event => { if (hasWork || job) { event.preventDefault(); event.returnValue = ''; } });
addEventListener('pagehide', () => { controlWindow?.close(); job?.controller.abort(); job?.session?.cancel(); pause(); releaseVideo(video); annotation?.dispose(); if (source) URL.revokeObjectURL(source.url); if (output) URL.revokeObjectURL(output.url); for (const [url, entry] of downloadUrls) { clearTimeout(entry.timer); URL.revokeObjectURL(url); } dropUndo(); model.images.forEach(image => URL.revokeObjectURL(image.thumbnailUrl)); void store.dispose(); });
