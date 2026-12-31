export const LIMITS = Object.freeze({ fileBytes: 128 * 1024 ** 2, ramBytes: 64 * 1024 ** 2, pendingBytes: 16 * 1024 ** 2, seconds: 300, width: 3840, height: 2160, images: 12, markers: 24, actions: 64, points: 1024, text: 131072 });
export function finite(value, name = 'Värde') { const n = Number(value); if (!Number.isFinite(n)) throw new Error(`${name} måste vara ett ändligt tal.`); return n; }
export function interval(start, end, duration) { start = finite(start, 'Start'); end = finite(end, 'Slut'); if (start < 0 || end <= start || end > duration) throw new Error('Ange ett intervall inom videon, med slut efter start.'); return { start, end }; }
export function keepIntervals(duration, edits = {}) {
  duration = finite(duration, 'Videolängd');
  const trim = interval(edits.start ?? 0, edits.end ?? duration, duration);
  const cuts = (edits.cuts ?? []).map(c => interval(c.start, c.end, duration)).filter(c => c.end > trim.start && c.start < trim.end).sort((a, b) => a.start - b.start);
  const kept = []; let cursor = trim.start;
  for (const cut of cuts) { if (cut.start > cursor) kept.push({ start: cursor, end: Math.min(cut.start, trim.end) }); cursor = Math.max(cursor, cut.end); }
  if (cursor < trim.end) kept.push({ start: cursor, end: trim.end });
  if (!kept.length) throw new Error('Behåll minst ett avsnitt av videon.');
  return kept;
}
export function normalizedRect(rect) {
  const r = Object.fromEntries(['x', 'y', 'width', 'height'].map(k => [k, finite(rect[k], k)]));
  if (r.x < 0 || r.y < 0 || r.width <= 0 || r.height <= 0 || r.x + r.width > 1.000001 || r.y + r.height > 1.000001) throw new Error('Rektangeln måste rymmas i bilden. Ange värden mellan 0 och 1.');
  return r;
}
export function validateEdits(duration, edits) {
  const ranges = keepIntervals(duration, edits);
  const covers = (edits.covers ?? []).map(c => ({ ...interval(c.start, c.end, duration), ...normalizedRect(c), ...coverStyle(c) }));
  return structuredClone({ start: edits.start ?? 0, end: edits.end ?? duration, cuts: edits.cuts ?? [], covers, crop: cropRect(edits.crop), ranges });
}
// A black cover redacts; a frame only outlines and is always drawn beneath every cover.
export function coverStyle({ kind = 'cover', color = '#ef553d' }) {
  if (kind === 'cover') return { kind, color: '#000000' };
  if (kind !== 'frame') throw new Error('Välj svart ruta eller färgad ram.');
  if (typeof color !== 'string' || !/^#[0-9a-f]{6}$/i.test(color)) throw new Error('Ramens färg måste anges som #rrggbb.');
  return { kind, color: color.toLowerCase() };
}
// Prefilled fields round down, so a value read back never exceeds the bound it came from.
export function floorDecimals(value, digits = 3) { const f = 10 ** digits; return Math.floor(finite(value) * f + 1e-9) / f; }
function ceilDecimals(value, digits = 3) { const f = 10 ** digits; return Math.ceil(finite(value) * f - 1e-9) / f || 0; }
function roundDecimals(value, digits = 3) { const f = 10 ** digits; return Math.round(finite(value) * f) / f; }
// A dragged cover rounds outward so the fields still hide every dragged pixel; a dragged crop rounds inward so it never shows more.
export function coverFieldRect(rect) { const x = Math.min(.999, floorDecimals(rect.x)), y = Math.min(.999, floorDecimals(rect.y)), right = Math.min(1, ceilDecimals(rect.x + rect.width)), bottom = Math.min(1, ceilDecimals(rect.y + rect.height)); return { x, y, width: roundDecimals(right - x), height: roundDecimals(bottom - y) }; }
export function cropFieldRect(rect) { const x = ceilDecimals(rect.x), y = ceilDecimals(rect.y), right = floorDecimals(rect.x + rect.width), bottom = floorDecimals(rect.y + rect.height); return { x, y, width: Math.max(0, roundDecimals(right - x)), height: Math.max(0, roundDecimals(bottom - y)) }; }
export const FULL_FRAME = Object.freeze({ x: 0, y: 0, width: 1, height: 1 });
// A crop is a source-normalized region; at least 5 % of each side keeps the export from collapsing.
export function cropRect(crop = FULL_FRAME) { if (finite(crop.width, 'width') < .05 || finite(crop.height, 'height') < .05) throw new Error('Beskärningen måste vara minst 0,05 av bildens bredd och höjd.'); return normalizedRect(crop); }
export function isFullFrame(crop = FULL_FRAME) { return crop.x <= 0 && crop.y <= 0 && crop.width >= 1 && crop.height >= 1; }
export function cropSize(source, crop = FULL_FRAME) { return fitSize(Math.max(2, Math.round(source.width * crop.width)), Math.max(2, Math.round(source.height * crop.height))); }
// A cover ends before its end time, and no end time can pass the duration: the last frame is drawn just inside it.
export function frameTime(time, duration) { return Math.max(0, Math.min(time, duration - 0.001)); }
// During playback the picture on hand can be older or newer than the clock, so a cover hides every picture that belongs to it:
// from its start on either scale, until both have left it. release is the timestamp of the picture that is due at the end time.
export function coverShows(cover, time, shown = time) { return (time >= cover.start || shown >= cover.start) && (time < cover.end || shown < (cover.release ?? cover.start)); }
// Covers stay in source coordinates; a crop maps them into the cropped output. video is the element or one of its VideoFrames.
export function renderFrame(ctx, video, time, covers = [], crop = FULL_FRAME, shown = time) {
  const { width, height } = ctx.canvas, sourceWidth = video.videoWidth ?? video.displayWidth, sourceHeight = video.videoHeight ?? video.displayHeight;
  if (isFullFrame(crop)) ctx.drawImage(video, 0, 0, width, height);
  else ctx.drawImage(video, crop.x * sourceWidth, crop.y * sourceHeight, crop.width * sourceWidth, crop.height * sourceHeight, 0, 0, width, height);
  ctx.save(); ctx.globalAlpha = 1; ctx.globalCompositeOperation = 'source-over';
  const mapX = v => (v - crop.x) / crop.width * width, mapY = v => (v - crop.y) / crop.height * height, line = Math.max(3, Math.round(Math.min(width, height) / 120));
  const box = c => { const x = Math.floor(mapX(c.x)), y = Math.floor(mapY(c.y)); return [x, y, Math.ceil(mapX(c.x + c.width) - 1e-9) - x, Math.ceil(mapY(c.y + c.height) - 1e-9) - y]; };
  const active = covers.filter(c => coverShows(c, time, shown));
  ctx.lineWidth = line; ctx.setLineDash?.([]);
  for (const c of active) if (c.kind === 'frame') { const [x, y, w, h] = box(c); ctx.strokeStyle = c.color; ctx.strokeRect(x + line / 2, y + line / 2, Math.max(0, w - line), Math.max(0, h - line)); }
  ctx.fillStyle = '#000';
  for (const c of active) if (c.kind !== 'frame') ctx.fillRect(...box(c));
  ctx.restore();
}
// What is left of rect outside hole, as up to four rectangles. Slivers from rounding are nothing.
function outside(rect, hole) {
  const right = rect.x + rect.width, bottom = rect.y + rect.height, x1 = Math.max(rect.x, hole.x), y1 = Math.max(rect.y, hole.y), x2 = Math.min(right, hole.x + hole.width), y2 = Math.min(bottom, hole.y + hole.height);
  if (x2 <= x1 || y2 <= y1) return [rect];
  return [{ x: rect.x, y: rect.y, width: rect.width, height: y1 - rect.y }, { x: rect.x, y: y2, width: rect.width, height: bottom - y2 }, { x: rect.x, y: y1, width: x1 - rect.x, height: y2 - y1 }, { x: x2, y: y1, width: right - x2, height: y2 - y1 }].filter(r => r.width > 1e-6 && r.height > 1e-6);
}
// shot is how an image was taken: its time, crop, covers and the covers drawn in the editor, all in source coordinates.
// True when a black cover that applies at that time would hide something the image still shows.
export function missesCover(shot, covers) {
  const black = list => list.filter(c => c.kind !== 'frame' && coverShows(c, shot.time)), hidden = [...black(shot.covers), ...(shot.drawn ?? [])], { crop } = shot;
  return black(covers).some(cover => {
    const x = Math.max(cover.x, crop.x), y = Math.max(cover.y, crop.y), width = Math.min(cover.x + cover.width, crop.x + crop.width) - x, height = Math.min(cover.y + cover.height, crop.y + crop.height) - y;
    if (width <= 1e-6 || height <= 1e-6) return false;
    return hidden.reduce((rest, hole) => rest.flatMap(r => outside(r, hole)), [{ x, y, width, height }]).length > 0;
  });
}
// Recording markers use the recorder clock; keep them inside the decoded file and at least 0,25 s apart.
// A move keeps the rules of Markera: one marker per 0.25 s and time order, and it may not push out another marker.
export function moveMarkerTime(times, index, time, duration) { const others = times.filter((_, i) => i !== index), next = markerTimes([...others, time], duration), moved = next.find(t => !others.includes(t)); return next.length === times.length && moved !== undefined ? { markers: next, index: next.indexOf(moved) } : null; }
export function markerTimes(times, duration) { duration = finite(duration, 'Videolängd'); const last = Math.max(0, duration - .05), kept = []; for (const time of [...times].map(Number).filter(Number.isFinite).sort((a, b) => a - b)) { const clamped = Math.min(Math.max(0, time), last); if (!kept.length || clamped - kept.at(-1) >= .25) kept.push(clamped); if (kept.length >= LIMITS.markers) break; } return kept; }
// An edits file holds times and rectangles only, never media or text, so it can travel next to the original video.
export const EDITS_FORMAT = 'screenprompt-web-edits';
const EDITS_BYTES = 256 * 1024, notEdits = () => new Error('Filen är inte en redigeringsfil från ScreenPrompt.');
export function editsDocument(source, edits, markers = []) {
  const checked = validateEdits(source.duration, edits);
  return JSON.stringify({ format: EDITS_FORMAT, version: 1, video: { duration: source.duration, width: source.width, height: source.height }, edits: { start: checked.start, end: checked.end, cuts: checked.cuts.map(({ start, end }) => ({ start, end })), covers: checked.covers.map(({ start, end, x, y, width, height, kind, color }) => ({ start, end, x, y, width, height, kind, color })), crop: checked.crop }, markers: markerTimes(markers, source.duration) }, null, 2);
}
export function readEditsDocument(text, source) {
  text = String(text); if (text.length > EDITS_BYTES) throw new Error('Filen med redigeringar får vara högst 256 KiB.');
  let doc; try { doc = JSON.parse(text); } catch { throw notEdits(); }
  if (doc?.format !== EDITS_FORMAT || doc.version !== 1 || !doc.edits || typeof doc.edits !== 'object' || Array.isArray(doc.edits) || !doc.video || typeof doc.video !== 'object') throw notEdits();
  const { duration, width, height } = doc.video; if (![duration, width, height].every(Number.isFinite)) throw notEdits();
  if (!(Math.abs(duration - source.duration) <= .1) || width !== source.width || height !== source.height) throw new Error(`Redigeringarna hör till en video på ${duration.toFixed(2).replace('.', ',')} s och ${width} × ${height}. Öppna samma video först.`);
  const list = (value, max, name) => { if (value === undefined) return []; if (!Array.isArray(value) || value.length > max) throw new Error(`Filen får innehålla högst ${max} ${name}.`); return value; };
  // JSON values must already be numbers: Number() would accept "1", null, true and [1], and a deeply nested array overflows the stack.
  const number = value => typeof value === 'number' ? value : NaN, rect = r => ({ x: number(r?.x), y: number(r?.y), width: number(r?.width), height: number(r?.height) });
  // Another browser can read the same file as up to 0,1 s shorter: a saved time inside the saved length then means the end of this video.
  const time = value => { const saved = number(value); return saved > source.duration && saved <= duration ? source.duration : saved; }, past = item => number(item?.start) < number(item?.end) && time(item?.start) === source.duration && time(item?.end) === source.duration;
  const cuts = list(doc.edits.cuts, 64, 'mittklipp').filter(c => !past(c)).map(c => interval(time(c?.start), time(c?.end), source.duration)), trim = interval(doc.edits.start === undefined ? 0 : time(doc.edits.start), doc.edits.end === undefined ? source.duration : time(doc.edits.end), source.duration);
  const covers = list(doc.edits.covers, 64, 'övertäckningar').filter(c => !past(c)).map(c => ({ start: time(c?.start), end: time(c?.end), ...rect(c), kind: c?.kind, color: c?.color }));
  const checked = validateEdits(source.duration, { ...trim, cuts, covers, crop: doc.edits.crop === undefined ? FULL_FRAME : rect(doc.edits.crop) });
  return { edits: { start: checked.start, end: checked.end, cuts: checked.cuts, covers: checked.covers, crop: checked.crop }, markers: markerTimes(list(doc.markers, LIMITS.markers, 'tidpunkter').map(time => finite(number(time), 'Tidpunkt')), source.duration) };
}
export function fitSize(width, height) { const scale = Math.min(1, 1280 / width, 720 / height); return { width: Math.max(2, Math.round(width * scale / 2) * 2), height: Math.max(2, Math.round(height * scale / 2) * 2) }; }
export function boundedText(text) { text = String(text); if (text.length > LIMITS.text) throw new Error('Texten får innehålla högst 131 072 tecken.'); return text; }
// The place has two digits, so that a folder sorts the files like the list; the time is written like the image label.
// What a new video would throw away: edits, marked times and a finished export. Images and text stay.
// The end field shows the length rounded down to milliseconds, so an end saved from it unchanged is no edit.
export function hasSourceWork(edits, duration, markers, exported) { return Boolean(exported) || markers.length > 0 || edits.cuts.length > 0 || edits.covers.length > 0 || !isFullFrame(edits.crop) || edits.start > 0 || edits.end < floorDecimals(duration); }
// The page cannot see whether a started download was saved or cancelled, so a downloaded recording is asked about too.
export function replaceQuestion(unsavedRecording, pendingUndo, downloadStarted = false) { return `${unsavedRecording ? 'Inspelningen är inte nedladdad och försvinner. ' : downloadStarted ? 'Kontrollera att originalet är sparat på datorn. Inspelningen försvinner här. ' : ''}Redigeringarna, de markerade tidpunkterna och den exporterade videon försvinner. Bilderna och texten finns kvar.${pendingUndo ? ' Den senaste borttagningen går inte längre att ångra.' : ''}`; }
export function imageFilename(position, time) { return `ScreenPrompt-bild-${String(position).padStart(2, '0')}-${finite(time, 'Bildtid').toFixed(2).replace('.', ',')}s.png`; }
// Closing an image loses only what is visible; an image without visible marks closes without a question.
export function discardQuestion(marks) { return marks > 0 ? `${marks} ${marks === 1 ? 'markering' : 'markeringar'} försvinner.` : null; }
export class PromptModel {
  original = ''; draft = ''; images = []; revision = 0;
  commit(text) { this.original = boundedText(text); }
  setDraft(text) { this.draft = boundedText(text); }
  generate() { this.draft = this.original; return this.draft; }
  addImage(image) { if (this.images.length >= LIMITS.images) throw new Error('Du kan behålla högst tolv bilder. Ta bort en bild först.'); this.images.push({ ...image, id: crypto.randomUUID(), selected: true }); this.revision++; return this.images.at(-1); }
  move(id, direction) { const i = this.images.findIndex(x => x.id === id), j = i + direction; if (i < 0 || !Number.isInteger(direction) || j < 0 || j >= this.images.length) return -1; [this.images[i], this.images[j]] = [this.images[j], this.images[i]]; this.revision++; return j; }
  remove(id) { const i = this.images.findIndex(x => x.id === id); if (i < 0) return null; this.revision++; return this.images.splice(i, 1)[0]; }
  restore(image, index) { if (this.images.length >= LIMITS.images) throw new Error('Du kan behålla högst tolv bilder. Ta bort en bild först.'); this.images.splice(Math.min(Math.max(0, index), this.images.length), 0, image); this.revision++; return image; }
  selected() { return this.images.filter(x => x.selected); }
}
