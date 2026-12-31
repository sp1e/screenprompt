import test from 'node:test';
import assert from 'node:assert/strict';
import { ReviewWork } from '../lib/review.mjs';

const film = (more = {}) => ({ duration: 10, size: 1000, width: 640, height: 360, recorded: false, ...more });
const cover = { start: 1, end: 5, x: .1, y: .1, width: .2, height: .2, mode: 'cover' };
function setup(video = film(), marks = []) {
  const changes = [], released = [], work = new ReviewWork({ onChange: parts => changes.push(parts), onRelease: image => released.push(image.thumbnailUrl) });
  work.open(video, marks); changes.length = 0; return { work, changes, released };
}
const shoot = (work, time, name = `t${time}`) => work.addImage({ blob: {}, thumbnailUrl: name, time, shot: work.shotAt(time) });

test('every change tells the page once what changed and marks the work as unsaved', () => {
  const changes = [], work = new ReviewWork({ onChange: parts => changes.push(parts) }); assert.equal(work.dirty, false);
  work.open(film(), [2]); assert.deepEqual(changes, [{ video: true, edits: true, markers: true }]); assert.deepEqual(work.markers, [2]); assert.equal(work.dirty, true);
  changes.length = 0; work.putEdit('covers', -1, cover); assert.deepEqual(changes, [{ edits: true }]);
  changes.length = 0; work.mark(4); assert.deepEqual(changes, [{ markers: true, marker: 4 }]);
  changes.length = 0; const image = shoot(work, 3); assert.deepEqual(changes, [{ images: true, added: true }]);
  changes.length = 0; work.selectImage(image, false); assert.deepEqual(changes, [{ selection: true }]); assert.deepEqual(work.selected(), []);
  work.clear(); assert.equal(work.dirty, false); assert.equal(work.video, null); assert.deepEqual(work.images, []); assert.deepEqual(work.markers, []);
});
test('invalid edits change nothing and keep the undo', () => {
  const { work, changes } = setup(); work.putEdit('cuts', -1, { start: 2, end: 3 }); work.remove('cuts', 0, 'klipp 1'); changes.length = 0; const before = work.edits;
  assert.throws(() => work.putEdit('cuts', -1, { start: 8, end: 7 })); assert.equal(work.edits, before); assert.deepEqual(changes, []); assert.equal(work.undo.name, 'klipp 1');
});
test('an edit replaces its own place and never changes the earlier edits object', () => {
  const { work } = setup(); work.putEdit('cuts', -1, { start: 1, end: 2 }); work.putEdit('cuts', -1, { start: 4, end: 5 }); const before = work.edits;
  work.putEdit('cuts', 0, { start: 1, end: 3 }); assert.deepEqual(work.edits.cuts, [{ start: 1, end: 3 }, { start: 4, end: 5 }]); assert.deepEqual(before.cuts[0], { start: 1, end: 2 });
});
test('markers keep their order and refuse a time within 0,25 s', () => {
  const { work, changes } = setup(film(), [2, 6]); changes.length = 0;
  assert.equal(work.mark(2.1), -1); assert.deepEqual(changes, []); assert.equal(work.mark(4), 1); assert.deepEqual(work.markers, [2, 4, 6]);
  assert.equal(work.moveMarker(0, 4.1), -1); assert.equal(work.moveMarker(0, 8), 2); assert.deepEqual(work.markers, [4, 6, 8]);
});
test('a removal is undone in its place until something else changes', () => {
  const { work, changes, released } = setup(film(), [2, 6]); const a = shoot(work, 2), b = shoot(work, 6);
  work.remove('markers', 0, 'tidpunkt 1'); assert.deepEqual(work.markers, [6]); assert.deepEqual(work.undoRemove(), { name: 'tidpunkt 1', field: 'markers', index: 0, image: null }); assert.deepEqual(work.markers, [2, 6]); assert.equal(changes.at(-1).marker, 2);
  assert.equal(work.undoRemove(), null);
  work.remove('images', 0, 'bild 1'); work.selectImage(b, false); assert.equal(work.undo.name, 'bild 1', 'A choice keeps the undo'); assert.deepEqual(released, []);
  assert.equal(work.undoRemove().image, a); assert.deepEqual(work.images, [a, b]); assert.deepEqual(released, []);
  work.remove('images', 0, 'bild 1'); work.mark(4); assert.equal(work.undo, null); assert.deepEqual(released, ['t2'], 'The thumbnail is freed when the undo ends');
});
test('a removal of something that is gone changes nothing', () => {
  const { work, changes, released } = setup(); shoot(work, 1); work.remove('images', 0, 'bild 1'); changes.length = 0;
  for (const field of ['images', 'markers', 'cuts', 'covers']) assert.equal(work.remove(field, 0, 'x'), false);
  assert.deepEqual(changes, []); assert.deepEqual(released, []); assert.equal(work.undo.name, 'bild 1');
});
test('a second removal ends the first one, and clearing frees every thumbnail once', () => {
  const { work, released } = setup(); shoot(work, 1); shoot(work, 2); shoot(work, 3);
  work.remove('images', 0, 'bild 1'); work.remove('images', 0, 'bild 1'); assert.deepEqual(released, ['t1']); work.clear(); assert.deepEqual(released.sort(), ['t1', 't2', 't3']);
});
test('an image lacks a cover that was added after it, until the cover is gone', () => {
  const { work } = setup(); const before = shoot(work, 2), outside = shoot(work, 8); work.putEdit('covers', -1, cover); const after = shoot(work, 2);
  assert.deepEqual([before, outside, after].map(image => work.lacksCover(image)), [true, false, false]); assert.deepEqual(work.lacking(), [1]);
  work.selectImage(before, false); assert.deepEqual(work.lacking(), []); assert.deepEqual(work.lacking([before]), [1]);
  work.remove('covers', 0, 'ruta 1'); assert.equal(work.lacksCover(before), false); work.undoRemove(); assert.equal(work.lacksCover(before), true);
});
test('a missing cover follows the image to the next video, and the same file is checked again', () => {
  const { work } = setup(); const first = shoot(work, 2); work.putEdit('covers', -1, cover); work.open(film({ size: 5 })); assert.equal(work.lacksCover(first), true);
  const second = shoot(work, 2); work.open(film({ size: 5 })); assert.equal(work.lacksCover(second), false); work.putEdit('covers', -1, cover); assert.equal(work.lacksCover(second), true);
  assert.equal(work.imageAt(2), -1, 'An image from another opening does not belong to a marker here');
});
test('a new video asks only when something would be lost', () => {
  const { work } = setup(); assert.equal(work.lossOnNewVideo(false), null); assert.equal(work.hasEdits, false); assert.ok(work.lossOnNewVideo(true));
  work.putEdit('cuts', -1, { start: 1, end: 2 }); assert.ok(work.lossOnNewVideo(false)); assert.equal(work.hasEdits, true);
  work.remove('cuts', 0, 'klipp 1'); assert.equal(work.hasEdits, false); assert.ok(work.lossOnNewVideo(false), 'The undo would be lost');
  assert.ok(setup(film({ recorded: true })).work.lossOnNewVideo(false)); assert.equal(new ReviewWork().lossOnNewVideo(true), null);
});
test('the export key follows the edits and the sound, and comes back with an undo', () => {
  const { work } = setup(); work.putEdit('covers', -1, cover); const key = work.exportKey(true); assert.notEqual(work.exportKey(false), key);
  work.mark(3); assert.equal(work.exportKey(true), key, 'A marker is not in the export'); work.remove('covers', 0, 'ruta 1'); assert.notEqual(work.exportKey(true), key); work.undoRemove(); assert.equal(work.exportKey(true), key);
});
test('text that is too long is refused but still counts as work', () => {
  const work = new ReviewWork(); assert.throws(() => work.setDraft('x'.repeat(5_000_000))); assert.equal(work.dirty, true); assert.equal(work.draft, '');
});
