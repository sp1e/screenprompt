import test from 'node:test';
import assert from 'node:assert/strict';
import { EDITS_FORMAT, FULL_FRAME, LIMITS, coverFieldRect, cropFieldRect, cropRect, cropSize, discardQuestion, frameTime, hasSourceWork, imageFilename, missesCover, replaceQuestion, floorDecimals, keepIntervals, markerTimes, moveMarkerTime, normalizedRect, PromptModel, readEditsDocument, editsDocument, validateEdits, renderFrame, fitSize } from '../lib/domain.mjs';
import { PenTrail, drawnCovers, penCurve, validateAction } from '../lib/annotations.mjs';
import { crc32, promptZip } from '../lib/zip.mjs';
test('trim and overlapping cuts retain ordered half-open source ranges', () => { assert.deepEqual(keepIntervals(10, { start: 1, end: 9, cuts: [{ start: 4, end: 6 }, { start: 3, end: 5 }, { start: 7, end: 8 }] }), [{ start: 1, end: 3 }, { start: 6, end: 7 }, { start: 8, end: 9 }]); });
test('nonfinite, invalid trim, empty result and invalid rectangles fail', () => { for (const edits of [{ start: NaN }, { start: 5, end: 2 }, { cuts: [{ start: 0, end: 10 }] }]) assert.throws(() => keepIntervals(10, edits)); assert.throws(() => normalizedRect({ x: .9, y: .1, width: .2, height: .2 })); assert.throws(() => validateEdits(5, { covers: [{ start: 0, end: 6, x: 0, y: 0, width: 1, height: 1 }] })); });
test('same source clock selects opaque redaction with outward pixel rounding', () => { const calls = [], ctx = { canvas: { width: 100, height: 100 }, drawImage() {}, save() {}, restore() {}, fillRect(...args) { calls.push(args); } }; const cover = { start: 2, end: 4, x: .101, y: .101, width: .2, height: .2 }; renderFrame(ctx, {}, 2, [cover]); assert.deepEqual(calls, [[10, 10, 21, 21]]); renderFrame(ctx, {}, 4, [cover]); assert.equal(calls.length, 1); assert.equal(ctx.globalAlpha, 1); assert.equal(ctx.fillStyle, '#000'); });
test('720p fit keeps aspect ratio and never upscales', () => { assert.deepEqual(fitSize(3840, 2160), { width: 1280, height: 720 }); assert.deepEqual(fitSize(320, 180), { width: 320, height: 180 }); });
test('closing an image asks only when visible marks would be lost, in Swedish singular and plural', () => {
  assert.equal(discardQuestion(0), null);
  assert.equal(discardQuestion(1), '1 markering försvinner.');
  assert.equal(discardQuestion(6), '6 markeringar försvinner.');
  assert.equal(discardQuestion(LIMITS.actions), '64 markeringar försvinner.');
});
test('a removed image comes back in its place as the same object, and only list changes count', () => {
  const p = new PromptModel(), labels = () => p.images.map(x => x.label); assert.equal(p.revision, 0);
  const a = p.addImage({ label: 'a' }), b = p.addImage({ label: 'b' }); p.addImage({ label: 'c' }); assert.equal(p.revision, 3);
  p.move(a.id, -1); assert.equal(p.revision, 3, 'A move that does not happen changes nothing');
  assert.equal(p.remove('missing'), null); assert.equal(p.revision, 3);
  b.selected = false; const removed = p.remove(b.id); assert.equal(removed, b); assert.deepEqual(labels(), ['a', 'c']); assert.equal(p.revision, 4);
  assert.equal(p.restore(removed, 1), b); assert.equal(p.images[1], b); assert.equal(p.images[1].selected, false); assert.deepEqual(labels(), ['a', 'b', 'c']); assert.equal(p.revision, 5);
  p.move(a.id, 1); assert.deepEqual(labels(), ['b', 'a', 'c']); assert.equal(p.revision, 6);
  p.restore(p.remove(a.id), 99); assert.deepEqual(labels(), ['b', 'c', 'a'], 'An index past the end restores last');
  for (let n = 3; n < 12; n++) p.addImage({}); const revision = p.revision; assert.throws(() => p.restore({ label: 'x' }, 0), /högst tolv bilder/); assert.equal(p.images.length, 12); assert.equal(p.revision, revision);
});
test('an image move returns its new place, and a move past either end returns -1 and changes nothing', () => {
  const p = new PromptModel(), a = p.addImage({ label: 'a' }), b = p.addImage({ label: 'b' }), labels = () => p.images.map(x => x.label);
  assert.equal(p.move(a.id, -1), -1); assert.equal(p.move(b.id, 1), -1); assert.equal(p.move('missing', 1), -1); assert.equal(p.move(a.id, NaN), -1); assert.equal(p.move(a.id, 0.5), -1); assert.equal(p.revision, 2, 'A move that does not happen changes nothing');
  assert.equal(p.move(b.id, -1), 0); assert.deepEqual(labels(), ['b', 'a']); assert.equal(p.revision, 3);
  assert.equal(p.move(b.id, 1), 1); assert.deepEqual(labels(), ['a', 'b']); assert.equal(p.revision, 4);
});
test('the last frame is drawn inside a cover that ends at the end of the video', () => {
  assert.equal(frameTime(3, 10), 3); assert.ok(frameTime(10, 10) < 10); assert.ok(frameTime(12.3456, 12.3456) < 12.345, 'The default cover end is the duration floored to three decimals');
  assert.equal(frameTime(0, 0), 0); assert.equal(frameTime(-1, 10), 0);
});
test('a video has work to lose when it has edits, marked times or an export', () => {
  const fresh = () => ({ start: 0, end: 6, cuts: [], covers: [], crop: { ...FULL_FRAME } });
  assert.equal(hasSourceWork(fresh(), 6, [], false), false);
  assert.equal(hasSourceWork(fresh(), 6, [1.5], false), true); assert.equal(hasSourceWork(fresh(), 6, [], true), true);
  assert.equal(hasSourceWork({ ...fresh(), start: 0.5 }, 6, [], false), true); assert.equal(hasSourceWork({ ...fresh(), end: 5.5 }, 6, [], false), true);
  assert.equal(hasSourceWork({ ...fresh(), cuts: [{ start: 2, end: 4 }] }, 6, [], false), true); assert.equal(hasSourceWork({ ...fresh(), covers: [{}] }, 6, [], false), true);
  assert.equal(hasSourceWork({ ...fresh(), crop: { x: 0.1, y: 0, width: 0.9, height: 1 } }, 6, [], false), true);
  // The end field shows the length rounded down to milliseconds, so saving it unchanged is no edit.
  assert.equal(hasSourceWork({ ...fresh(), end: floorDecimals(6.0437) }, 6.0437, [], false), false); assert.equal(hasSourceWork({ ...fresh(), end: 6.042 }, 6.0437, [], false), true);
});
test('the question before a new video names what is lost', () => {
  const base = 'Redigeringarna, de markerade tidpunkterna och den exporterade videon försvinner. Bilderna och texten finns kvar.';
  assert.equal(replaceQuestion(false, false), base); assert.equal(replaceQuestion(true, false), `Inspelningen är inte nedladdad och försvinner. ${base}`);
  assert.equal(replaceQuestion(false, true), `${base} Den senaste borttagningen går inte längre att ångra.`);
});
test('a text mark needs a text', () => {
  assert.throws(() => validateAction({ tool: 'text', points: [{ x: 0.1, y: 0.1 }], text: '  ' }), /Skriv en text/);
  assert.equal(validateAction({ tool: 'text', points: [{ x: 0.1, y: 0.1 }], text: 'Här' }).text, 'Här'); assert.equal(validateAction({ tool: 'pen', points: [{ x: 0.1, y: 0.1 }] }).text, '');
});
test('an image file name carries the place and the time with a decimal comma', () => {
  assert.equal(imageFilename(1, 2.5), 'ScreenPrompt-bild-01-2,50s.png'); assert.equal(imageFilename(12, 0.799999), 'ScreenPrompt-bild-12-0,80s.png'); assert.throws(() => imageFilename(1, NaN));
});
test('prompt draft does not mutate original; selected images have explicit order', () => { const p = new PromptModel(); p.commit('original'); p.generate(); p.setDraft('draft'); assert.equal(p.original, 'original'); p.addImage({ label: 'a' }); const b = p.addImage({ label: 'b' }); p.move(b.id, -1); p.images[1].selected = false; assert.deepEqual(p.selected().map(x => x.label), ['b']); for (let n = 2; n < 12; n++) p.addImage({}); assert.throws(() => p.addImage({})); assert.throws(() => p.setDraft('a'.repeat(LIMITS.text + 1))); });
test('annotation actions bound point count and reject nonfinite coordinates', () => { assert.equal(validateAction({ tool: 'pen', points: Array.from({ length: LIMITS.points + 1 }, () => ({ x: .2, y: .3 })) }).points.length, LIMITS.points); assert.throws(() => validateAction({ tool: 'cover', points: [{ x: NaN, y: 0 }] })); });
test('ZIP STORE contains exact current draft and selected flattened image bytes', async () => { assert.equal(crc32(new TextEncoder().encode('123456789')), 0xcbf43926); const zip = await promptZip('current draft', [{ blob: new Blob([Uint8Array.from([137, 80, 78, 71])]) }]); const bytes = new Uint8Array(await zip.arrayBuffer()), v = new DataView(bytes.buffer), entries = []; let pos = 0; while (v.getUint32(pos, true) === 0x04034b50) { const size = v.getUint32(pos + 18, true), length = v.getUint16(pos + 26, true); const name = new TextDecoder().decode(bytes.slice(pos + 30, pos + 30 + length)); entries.push({ name, content: bytes.slice(pos + 30 + length, pos + 30 + length + size) }); pos += 30 + length + size; } assert.deepEqual(entries.map(e => e.name), ['prompt.txt', 'bild-01.png']); assert.equal(new TextDecoder().decode(entries[0].content), 'current draft'); assert.deepEqual([...entries[1].content], [137, 80, 78, 71]); });
test('recording markers are sorted, clamped inside the file, deduplicated within 0.25 s and capped', () => { assert.deepEqual(markerTimes([4, -1, 1, 1.1, NaN, 12, 'x'], 10), [0, 1, 4, 9.95]); assert.deepEqual(markerTimes([], 5), []); assert.equal(markerTimes(Array.from({ length: 40 }, (_, i) => i), 100).length, LIMITS.markers); assert.throws(() => markerTimes([1], NaN)); });
test('crop keeps a normalized region, sizes the export from that region and maps covers into it', () => { assert.deepEqual(validateEdits(5, {}).crop, FULL_FRAME); assert.deepEqual(validateEdits(5, { crop: { x: .25, y: 0, width: .5, height: .5 } }).crop, { x: .25, y: 0, width: .5, height: .5 }); for (const crop of [{ x: .6, y: 0, width: .5, height: .5 }, { x: 0, y: 0, width: .04, height: .5 }, { x: 0, y: 0, width: .5, height: NaN }]) assert.throws(() => validateEdits(5, { crop })); assert.deepEqual(cropSize({ width: 3840, height: 2160 }, { x: 0, y: 0, width: .5, height: .5 }), { width: 1280, height: 720 }); assert.deepEqual(cropSize({ width: 1280, height: 720 }, { x: 0, y: 0, width: .5, height: .5 }), { width: 640, height: 360 }); const draws = [], fills = [], ctx = { canvas: { width: 100, height: 100 }, drawImage(...args) { draws.push(args); }, save() {}, restore() {}, fillRect(...args) { fills.push(args); } }, video = { videoWidth: 400, videoHeight: 200 }; renderFrame(ctx, video, 1, [{ start: 0, end: 2, x: .1, y: .1, width: .2, height: .2 }], { x: 0, y: 0, width: .5, height: .5 }); assert.deepEqual(draws, [[video, 0, 0, 200, 100, 0, 0, 100, 100]]); assert.deepEqual(fills, [[20, 20, 40, 40]]); draws.length = 0; renderFrame(ctx, video, 1, [], FULL_FRAME); assert.deepEqual(draws, [[video, 0, 0, 100, 100]]); });
test('timed frames keep their colour, stroke inside the mapped region and never replace a black cover', () => { const edits = validateEdits(5, { covers: [{ start: 0, end: 2, x: .1, y: .1, width: .2, height: .2 }, { kind: 'frame', color: '#FF8800', start: 1, end: 3, x: .5, y: .5, width: .25, height: .25 }] }); assert.deepEqual(edits.covers.map(c => [c.kind, c.color]), [['cover', '#000000'], ['frame', '#ff8800']]); for (const bad of [{ kind: 'blur' }, { kind: 'frame', color: 'red' }]) assert.throws(() => validateEdits(5, { covers: [{ start: 0, end: 1, x: 0, y: 0, width: .5, height: .5, ...bad }] })); const fills = [], strokes = [], ctx = { canvas: { width: 200, height: 100 }, drawImage() {}, save() {}, restore() {}, fillRect(...args) { fills.push([this.fillStyle, ...args]); }, strokeRect(...args) { strokes.push([this.strokeStyle, this.lineWidth, ...args]); } }; renderFrame(ctx, {}, 1.5, edits.covers); assert.deepEqual(fills, [['#000', 20, 10, 40, 20]]); assert.deepEqual(strokes, [['#ff8800', 3, 101.5, 51.5, 47, 22]]); });
test('a black cover is painted after every frame, so a frame can never show through a redaction', () => { const calls = [], ctx = { canvas: { width: 100, height: 100 }, drawImage() {}, save() {}, restore() {}, fillRect() { calls.push('cover'); }, strokeRect() { calls.push('frame'); } }; const covers = validateEdits(5, { covers: [{ start: 0, end: 5, x: 0, y: 0, width: .5, height: .5 }, { kind: 'frame', start: 0, end: 5, x: 0, y: 0, width: .5, height: .5 }] }).covers; renderFrame(ctx, {}, 1, covers); assert.deepEqual(calls, ['frame', 'cover']); });
test('a dragged cover rounds outward so its field values still hide the whole drag, and a dragged crop rounds inward', () => {
  const drag = { x: .1009, y: .2009, width: .1999, height: .3 }, cover = coverFieldRect(drag), crop = cropFieldRect(drag);
  assert.deepEqual(cover, { x: .1, y: .2, width: .201, height: .301 });
  assert.ok(cover.x <= drag.x && cover.y <= drag.y && cover.x + cover.width >= drag.x + drag.width && cover.y + cover.height >= drag.y + drag.height, 'The cover holds the whole drag');
  assert.deepEqual(crop, { x: .101, y: .201, width: .199, height: .299 });
  assert.ok(crop.x >= drag.x && crop.y >= drag.y && crop.x + crop.width <= drag.x + drag.width + 1e-9 && crop.y + crop.height <= drag.y + drag.height + 1e-9, 'The crop stays inside the drag');
  assert.deepEqual(coverFieldRect({ x: .95, y: 0, width: .05, height: 1 }), { x: .95, y: 0, width: .05, height: 1 });
  assert.deepEqual(coverFieldRect({ x: .3, y: .3, width: .3, height: .3 }), { x: .3, y: .3, width: .3, height: .3 });
  assert.deepEqual(cropFieldRect(FULL_FRAME), { x: 0, y: 0, width: 1, height: 1 });
  assert.doesNotThrow(() => normalizedRect(coverFieldRect({ x: .9995, y: .9995, width: .0005, height: .0005 })));
});
test('a moved marker keeps the marker rules and reports where it landed', () => {
  assert.deepEqual(moveMarkerTime([1, 2.5], 0, 1.6, 6), { markers: [1.6, 2.5], index: 0 });
  assert.deepEqual(moveMarkerTime([1, 2.5], 0, 3, 6), { markers: [2.5, 3], index: 1 }, 'The moved marker takes its place in time order');
  assert.deepEqual(moveMarkerTime([1, 2.5], 1, 2.5, 6), { markers: [1, 2.5], index: 1 }, 'Moving to its own time is allowed');
  assert.equal(moveMarkerTime([1, 2.5], 0, 2.4, 6), null, 'Within 0.25 s of another marker');
  assert.equal(moveMarkerTime([1, 1.3, 3], 2, .9, 6), null, 'The move may not push out another marker');
  assert.deepEqual(moveMarkerTime([1, 2.5], 0, 9, 6), { markers: [2.5, 5.95], index: 1 }, 'A time past the end is clamped like Markera');
  assert.equal(moveMarkerTime([1, 2.5], 2, 4, 6), null, 'An index outside the list');
});
test('prefilled times round down so trim and cover times stay inside the video', () => { assert.equal(floorDecimals(10.1236), 10.123); assert.equal(floorDecimals(.57), .57); assert.doesNotThrow(() => validateEdits(10.1236, { end: floorDecimals(10.1236), covers: [{ start: 0, end: floorDecimals(10.1236), x: 0, y: 0, width: .5, height: .5 }] })); });
test('a click at the right or bottom edge still gives a cover, and a click while cropping asks for 0.05', () => {
  assert.deepEqual(coverFieldRect({ x: 1, y: 1, width: .001, height: .001 }), { x: .999, y: .999, width: .001, height: .001 });
  const click = cropFieldRect({ x: .5005, y: .5005, width: .001, height: .001 });
  assert.ok(click.width >= 0 && click.height >= 0, JSON.stringify(click));
  assert.throws(() => cropRect(click), /minst 0,05/);
  assert.throws(() => cropRect({ x: .5, y: .5, width: -.001, height: .2 }), /minst 0,05/);
  assert.throws(() => cropRect({ x: .9, y: 0, width: .2, height: .5 }), /rymmas i bilden/);
});
test('cover and crop field rects hold the drag over many drags and are stable when filled in again', () => {
  let s = 12345; const rnd = () => (s = (s * 1664525 + 1013904223) % 4294967296) / 4294967296;
  const pt = () => { const m = rnd(); return Math.max(0, Math.min(1, m < .3 ? Math.round(rnd() * 1000) / 1000 : m < .5 ? [0, 1, .001, .999][Math.floor(rnd() * 4)] : rnd())); };
  for (let i = 0; i < 20000; i++) {
    const a = { x: pt(), y: pt() }, b = { x: pt(), y: pt() }, d = { x: Math.min(a.x, b.x), y: Math.min(a.y, b.y), width: Math.max(.001, Math.abs(a.x - b.x)), height: Math.max(.001, Math.abs(a.y - b.y)) };
    const c = coverFieldRect(d), right = Math.min(1, d.x + d.width), bottom = Math.min(1, d.y + d.height);
    assert.ok(c.x <= d.x + 1e-12 && c.y <= d.y + 1e-12 && c.x + c.width >= right - 1e-12 && c.y + c.height >= bottom - 1e-12, JSON.stringify(d));
    assert.doesNotThrow(() => normalizedRect(c), JSON.stringify(d));
    const k = cropFieldRect(d); assert.ok(k.width >= 0 && k.height >= 0, JSON.stringify(d));
    if (d.width >= .06 && d.height >= .06) { assert.ok(k.x >= d.x - 1e-12 && k.y >= d.y - 1e-12 && k.x + k.width <= d.x + d.width + 1e-9 && k.y + k.height <= d.y + d.height + 1e-9, JSON.stringify(d)); assert.doesNotThrow(() => cropRect(k), JSON.stringify(d)); }
    assert.deepEqual(cropFieldRect(k), k); assert.deepEqual(coverFieldRect(c), c);
  }
});
test('an edits file round-trips times and rectangles and refuses another video or a foreign file', () => {
  const source = { duration: 6, width: 1280, height: 720 }, edits = { start: .5, end: 5.5, cuts: [{ start: 2, end: 4 }], covers: [{ start: 0, end: 6, x: .1, y: .1, width: .2, height: .2, kind: 'frame', color: '#00FFFF' }], crop: { x: 0, y: 0, width: .5, height: .5 } };
  const text = editsDocument(source, edits, [1, 1.1, 3]), doc = JSON.parse(text);
  assert.equal(doc.format, EDITS_FORMAT); assert.deepEqual(Object.keys(doc).sort(), ['edits', 'format', 'markers', 'version', 'video']); assert.deepEqual(doc.markers, [1, 3]);
  const opened = readEditsDocument(text, { ...source, duration: 6.04 });
  assert.deepEqual(opened.edits.cuts, [{ start: 2, end: 4 }]); assert.deepEqual(opened.edits.covers.map(c => [c.kind, c.color, c.x]), [['frame', '#00ffff', .1]]); assert.deepEqual(opened.edits.crop, edits.crop); assert.deepEqual([opened.edits.start, opened.edits.end], [.5, 5.5]); assert.deepEqual(opened.markers, [1, 3]);
  assert.throws(() => readEditsDocument(text, { ...source, duration: 7 }), /hör till en video på 6,00 s och 1280 × 720/);
  assert.throws(() => readEditsDocument(text, { ...source, width: 640 }), /Öppna samma video först/);
  for (const bad of ['{', '[]', 'null', JSON.stringify({ ...doc, format: 'other' }), JSON.stringify({ ...doc, version: 2 }), JSON.stringify({ ...doc, video: { ...doc.video, width: '<b>1280</b>' } })]) assert.throws(() => readEditsDocument(bad, source), /inte en redigeringsfil/);
  assert.throws(() => readEditsDocument(JSON.stringify({ ...doc, edits: { ...doc.edits, cuts: Array(65).fill({ start: 1, end: 2 }) } }), source), /högst 64 mittklipp/);
  assert.throws(() => readEditsDocument(JSON.stringify({ ...doc, edits: { ...doc.edits, covers: [{ ...doc.edits.covers[0], color: 'red' }] } }), source), /#rrggbb/);
  assert.throws(() => readEditsDocument(JSON.stringify({ ...doc, edits: { ...doc.edits, end: '<script>' } }), source), /ändligt tal/);
  assert.throws(() => readEditsDocument(' '.repeat(256 * 1024 + 1), source), /256 KiB/);
});
test('an edits file refuses values of the wrong JSON type with a Swedish message, never an internal error', () => {
  const source = { duration: 6, width: 1280, height: 720 }, cover = { start: 0, end: 6, x: .1, y: .1, width: .2, height: .2, kind: 'frame', color: '#00ffff' };
  const doc = JSON.parse(editsDocument(source, { start: 0, end: 6, cuts: [{ start: 2, end: 4 }], covers: [cover], crop: { x: 0, y: 0, width: .5, height: .5 } }, [1]));
  const refused = (edits, markers = doc.markers) => { const text = JSON.stringify({ ...doc, edits: { ...doc.edits, ...edits }, markers }); assert.throws(() => readEditsDocument(text, source), error => error.constructor === Error && /ändligt tal|#rrggbb/.test(error.message), JSON.stringify({ edits, markers }).slice(0, 80)); };
  refused({ covers: [{ ...cover, color: ['#aabbcc'] }] });
  refused({ start: '1' });
  refused({ cuts: [{ start: null, end: 2 }] });
  refused({ crop: { x: [0], y: 0, width: .5, height: .5 } });
  refused({ covers: [{ ...cover, x: '0.1' }] });
  refused({ end: true });
  refused({}, ['1']);
  refused({ start: null }); refused({ end: null }); refused({ crop: null });
  assert.throws(() => readEditsDocument(JSON.stringify({ ...doc, edits: [] }), source), /inte en redigeringsfil/);
  const deep = JSON.stringify(doc).replace('"start":0', `"start":${'['.repeat(100000)}${']'.repeat(100000)}`);
  assert.ok(deep.length < 256 * 1024); assert.throws(() => readEditsDocument(deep, source), error => error.constructor === Error && /ändligt tal/.test(error.message));
});
test('an edits file from a browser that reads the same video as slightly longer opens to the end of this one', () => {
  const longer = { duration: 6.0437, width: 1280, height: 720 }, edits = validateEdits(6.0437, { start: 1, end: 6.0437, cuts: [{ start: 2, end: 3 }, { start: 5, end: 6.0437 }], covers: [{ start: 4, end: 6.0437, x: 0, y: 0, width: .5, height: .5 }] }), text = editsDocument(longer, edits, []), doc = JSON.parse(text);
  for (const duration of [6.0436, 6.04, 5.96]) {
    const opened = readEditsDocument(text, { ...longer, duration }).edits;
    assert.equal(opened.end, duration); assert.deepEqual(opened.cuts.at(-1), { start: 5, end: duration }); assert.equal(opened.covers[0].end, duration); assert.deepEqual(opened.cuts[0], { start: 2, end: 3 });
  }
  const late = JSON.stringify({ ...doc, edits: { ...doc.edits, cuts: [{ start: 6.01, end: 6.04 }], covers: [{ ...doc.edits.covers[0], start: 6.01, end: 6.04 }] } }), opened = readEditsDocument(late, { ...longer, duration: 6 }).edits; assert.deepEqual([opened.cuts, opened.covers], [[], []], 'An item past the end of this video has nothing to hide');
  for (const [start, end] of [[1, 6.5], [6.02, 6.01], [3, 2]]) assert.throws(() => readEditsDocument(JSON.stringify({ ...doc, edits: { ...doc.edits, cuts: [{ start, end }] } }), { ...longer, duration: 6 }), `${start}-${end}`);
});
test('a cover follows the picture that is drawn, from its first picture until the picture due at its end', () => {
  const covered = (time, shown, release) => { let filled = false; renderFrame({ canvas: { width: 10, height: 10 }, drawImage() {}, save() {}, restore() {}, fillRect() { filled = true; } }, {}, time, [{ start: 2, end: 4, release, x: 0, y: 0, width: 1, height: 1 }], undefined, shown); return filled; };
  assert.deepEqual([covered(1.9, 1.9), covered(1.9, 2), covered(2, 1.9), covered(3, 3), covered(4, 4)], [false, true, true, true, false]);
  assert.deepEqual([covered(4.05, 3.97, 4), covered(4.05, 4, 4), covered(3.95, 4, 4)], [true, false, true]);
});
test('a downloaded recording is asked about too, since the page cannot see a cancelled save', () => { assert.equal(replaceQuestion(false, false, true), 'Kontrollera att originalet är sparat på datorn. Inspelningen försvinner här. Redigeringarna, de markerade tidpunkterna och den exporterade videon försvinner. Bilderna och texten finns kvar.'); });
test('an image misses a black cover that a new image at the same time would have', () => {
  const box = { start: 2, end: 4, x: .2, y: .2, width: .2, height: .2, kind: 'cover' }, taken = (covers = [], crop = FULL_FRAME, time = 3) => ({ time, crop, covers });
  assert.equal(missesCover(taken(), []), false); assert.equal(missesCover(taken(), [box]), true, 'The cover came after the image'); assert.equal(missesCover(taken([box]), [box]), false, 'The image has the cover');
  assert.equal(missesCover(taken(), [{ ...box, kind: 'frame', color: '#e5352b' }]), false, 'A frame hides nothing'); assert.equal(missesCover(taken([{ ...box, kind: 'frame' }]), [box]), true, 'A frame in the image is no cover');
  assert.deepEqual([1.9, 2, 3.9, 4].map(time => missesCover(taken([], FULL_FRAME, time), [box])), [false, true, true, false], 'Only covers of its time count');
  assert.equal(missesCover(taken([box]), [{ ...box, x: .25 }]), true, 'A moved cover'); assert.equal(missesCover(taken([box]), [{ ...box, width: .1 }]), false, 'A smaller cover is already hidden');
  assert.equal(missesCover(taken([{ ...box, start: 0, end: 2 }]), [box]), true, 'The cover in the video was not active when the image was taken');
  assert.equal(missesCover(taken([{ ...box, width: .1 }, { ...box, x: .3, width: .1 }]), [box]), false, 'Two covers hide it together'); assert.equal(missesCover(taken([{ ...box, width: .1 }, { ...box, x: .31, width: .1 }]), [box]), true, 'A gap between them shows');
  assert.equal(missesCover(taken([], { x: .5, y: .5, width: .5, height: .5 }), [box]), false, 'The crop left that part out'); assert.equal(missesCover(taken([], { x: .3, y: .3, width: .5, height: .5 }), [box]), true);
});
test('covers drawn in the image editor count, in the coordinates of the video', () => {
  const action = (tool, a, b) => validateAction({ tool, points: [a, b] }), crop = { x: .5, y: .5, width: .5, height: .5 }, cover = { start: 0, end: 5, x: .6, y: .6, width: .2, height: .2, kind: 'cover' };
  const drawn = drawnCovers([action('cover', { x: .8, y: .8 }, { x: .1, y: .1 }), action('rectangle', { x: 0, y: 0 }, { x: 1, y: 1 })], crop); assert.equal(drawn.length, 1); assert.ok(Math.abs(drawn[0].x - .55) < 1e-9 && Math.abs(drawn[0].width - .35) < 1e-9);
  assert.equal(missesCover({ time: 1, crop, covers: [], drawn }, [cover]), false); assert.equal(missesCover({ time: 1, crop, covers: [], drawn: [] }, [cover]), true);
});
// The positions along the drawn line, so a test can measure how sharply it turns.
function drawn(points) {
  const line = [points[0]]; let from = points[0];
  for (const { a, b, to } of penCurve(points)) {
    for (let i = 1; i <= 8; i++) { const t = i / 8, u = 1 - t, at = key => u ** 3 * from[key] + 3 * u * u * t * a[key] + 3 * u * t * t * b[key] + t ** 3 * to[key]; line.push({ x: at('x'), y: at('y') }); }
    from = to;
  }
  return line;
}
function sharpest(line) {
  let most = 0;
  for (let i = 1; i < line.length - 1; i++) { const a = Math.atan2(line[i].y - line[i - 1].y, line[i].x - line[i - 1].x), b = Math.atan2(line[i + 1].y - line[i].y, line[i + 1].x - line[i].x); most = Math.max(most, Math.abs(Math.atan2(Math.sin(b - a), Math.cos(b - a)))); }
  return most * 180 / Math.PI;
}
test('a hand-drawn arc in whole pixels becomes a smooth line that keeps its ends and its place', () => {
  const arc = Array.from({ length: 60 }, (_, i) => ({ x: Math.round(300 + 200 * Math.cos(i / 59 * Math.PI)), y: Math.round(300 - 200 * Math.sin(i / 59 * Math.PI)) })), line = drawn(arc);
  assert.ok(sharpest(arc) > 8, 'The positions themselves are angular'); assert.ok(sharpest(line) < 3, `The line turns ${sharpest(line)} degrees`);
  assert.deepEqual(line[0], arc[0]); assert.deepEqual(line.at(-1), arc.at(-1));
  for (const p of line) assert.ok(Math.abs(Math.hypot(p.x - 300, p.y - 300) - 200) < 1.5, 'The line stays where the hand drew it');
});
test('a corner that the hand meant stays a corner, and two positions are a straight line', () => {
  const corner = [{ x: 0, y: 0 }, { x: 60, y: 0 }, { x: 120, y: 0 }, { x: 120, y: 60 }, { x: 120, y: 120 }], nearest = Math.min(...drawn(corner).map(p => Math.hypot(p.x - 120, p.y)));
  assert.ok(nearest < 16, `The line passes ${nearest} from the corner`);
  for (const p of drawn([{ x: 0, y: 0 }, { x: 10, y: 20 }])) assert.ok(Math.abs(p.y - 2 * p.x) < 1e-9);
  assert.deepEqual(penCurve([{ x: 4, y: 5 }]), []);
});
test('the pen keeps the newest position and drops the ones that carry only rounding', () => {
  const size = { width: 1000, height: 500 }, trail = new PenTrail({ x: 0, y: 0 }, size, 3);
  for (const x of [.001, .002, .003, .004, .0045]) trail.add({ x, y: 0 });
  assert.deepEqual(trail.points, [{ x: 0, y: 0 }, { x: .003, y: 0 }, { x: .0045, y: 0 }]);
  trail.add({ x: .0045, y: 0 }); assert.equal(trail.points.length, 3, 'Releasing the button reports the same position again');
  const dot = new PenTrail({ x: .5, y: .5 }, size, 3); dot.add({ x: .501, y: .5 }); assert.deepEqual(dot.finish(), [{ x: .5, y: .5 }], 'A click that trembles is a dot');
  const line = new PenTrail({ x: 0, y: 0 }, size, 3); line.add({ x: 0, y: .01 }); assert.equal(line.finish().length, 2);
});
test('a long pen line never loses its end', () => {
  const trail = new PenTrail({ x: 0, y: 0 }, { width: 100000, height: 100000 }, .5);
  for (let i = 1; i <= LIMITS.points + 50; i++) trail.add({ x: i / 100000, y: 0 });
  assert.equal(trail.points.length, LIMITS.points); assert.deepEqual(trail.points.at(-1), { x: (LIMITS.points + 50) / 100000, y: 0 });
});
