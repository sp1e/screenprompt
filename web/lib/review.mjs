import { FULL_FRAME, LIMITS, PromptModel, frameTime, hasSourceWork, markerTimes, missesCover, moveMarkerTime, replaceQuestion, validateEdits } from './domain.mjs';

const noEdits = (end = 0) => ({ start: 0, end, cuts: [], covers: [], crop: { ...FULL_FRAME } });
function sameVideo(a, b) { return a === b || Boolean(a && b) && a.size === b.size && a.width === b.width && a.height === b.height && Math.abs(a.duration - b.duration) <= .1; }

// The work in the review: the open video, its edits and marked times, the images, the text and what the latest removal can bring back.
// Every change goes through a method here. It keeps the rules that belong together (unsaved work, undo, missing covers) and then
// tells the page once what changed, so no caller has to remember what follows from its change.
//
// onChange gets the parts that changed as true: video, edits, markers, images, selection. added is true when the only change is a new
// image, and marker is the time to show as chosen.
// The edits and marker lists are never changed in place. A method that throws has changed nothing.
// onRelease gets every image that is gone for good, so that the page can free its thumbnail.
export class ReviewWork {
  #model = new PromptModel(); #undo = null; #onChange; #onRelease;
  video = null; edits = noEdits(); markers = [];
  // True from the first work until the workspace is cleared: leaving the page then needs a question.
  dirty = false;
  constructor({ onChange = () => {}, onRelease = () => {} } = {}) { this.#onChange = onChange; this.#onRelease = onRelease; }

  get images() { return this.#model.images; }
  get original() { return this.#model.original; }
  get draft() { return this.#model.draft; }
  selected() { return this.#model.selected(); }
  // The latest removal while it can be undone: its name, its list (cuts, covers, markers or images) and its place there.
  get undo() { return this.#undo && { name: this.#undo.name, field: this.#undo.field, index: this.#undo.index }; }
  touch() { this.dirty = true; }

  // ---- The video
  // An image keeps the answer about missing covers that it had when its video was replaced, also when the same file is opened again.
  open(video, marks = []) {
    for (const image of this.images) image.earlier = this.lacksCover(image);
    this.video = video; this.edits = noEdits(video.duration); this.markers = markerTimes(marks, video.duration);
    this.#changed({ video: true, edits: true, markers: true });
  }
  clear() {
    this.releaseImages(); this.#model = new PromptModel(); this.#undo = null; this.video = null; this.edits = noEdits(); this.markers = [];
    this.#changed({ video: true, edits: true, markers: true, images: true }); this.dirty = false;
  }
  releaseImages() { for (const image of [...this.images, ...(this.#undo?.image ? [this.#undo.image] : [])]) this.#onRelease(image); }
  // What a new video would throw away, or null when nothing is lost.
  lossOnNewVideo(exported) {
    const { video } = this; if (!video || !(video.recorded || this.#undo || hasSourceWork(this.edits, video.duration, this.markers, exported))) return null;
    return replaceQuestion(video.recorded && !video.saved, Boolean(this.#undo), Boolean(video.recorded && video.saved));
  }
  // True when an edits file would replace something. The end field shows the length rounded down, so that end is no edit.
  get hasEdits() { return Boolean(this.video) && hasSourceWork(this.edits, this.video.duration, this.markers, false); }
  // An export belongs to the edits it was made from. It can lack a later cover unless the key is still the same.
  exportKey(audio) { return JSON.stringify({ ...this.edits, audio }); }

  // ---- Edits and marked times
  changeEdits(candidate) { validateEdits(this.video.duration, candidate); this.edits = candidate; this.#changed({ edits: true }); }
  // index replaces a cut or a cover in its place; -1 adds a new one.
  putEdit(field, index, item) { const list = this.edits[field]; this.changeEdits({ ...this.edits, [field]: index < 0 ? [...list, item] : list.map((old, i) => i === index ? item : old) }); }
  replaceEdits({ edits, markers }) { validateEdits(this.video.duration, edits); this.edits = edits; this.markers = markers; this.#changed({ edits: true, markers: true }); }
  // Returns the place of the new marker, or -1 when there is one within 0,25 s.
  mark(time) {
    const next = markerTimes([...this.markers, time], this.video.duration), added = next.find(t => !this.markers.includes(t));
    if (next.length === this.markers.length || added === undefined) return -1;
    this.markers = next; this.#changed({ markers: true, marker: added }); return next.indexOf(added);
  }
  moveMarker(index, time) {
    const moved = moveMarkerTime(this.markers, index, time, this.video.duration); if (!moved) return -1;
    this.markers = moved.markers; this.#changed({ markers: true, marker: moved.markers[moved.index] }); return moved.index;
  }

  // ---- Images
  // How an image is taken now. The image keeps its own covers, because the edits are never changed in place.
  shotAt(time) { return { owner: this.video, time: frameTime(time, this.video.duration), crop: this.edits.crop, covers: this.edits.covers }; }
  addImage({ blob, thumbnailUrl, time, shot }) { const image = this.#model.addImage({ blob, thumbnailUrl, time, shot }); this.#changed({ images: true, added: true }); return image; }
  // A choice does not end the undo: it changes no list.
  selectImage(image, selected) { image.selected = selected; this.dirty = true; this.#onChange({ selection: true }); }
  moveImage(id, direction) { const place = this.#model.move(id, direction); if (place >= 0) this.#changed({ images: true }); return place; }
  // The place of the image that was taken at a marker in this video, or -1.
  imageAt(time) { return this.images.findIndex(image => image.shot.owner === this.video && Math.abs(image.time - time) <= .06); }
  // An image is a finished picture, so a black cover that was added to its video later is not in it.
  lacksCover(image) { return Boolean(image.earlier) || sameVideo(image.shot.owner, this.video) && missesCover(image.shot, this.edits.covers); }
  // The places, from 1, of those images that lack a cover.
  lacking(images = this.selected()) { return this.images.flatMap((image, i) => images.includes(image) && this.lacksCover(image) ? [i + 1] : []); }

  // ---- The latest removal
  // A removed image is kept until the undo ends, with its thumbnail. Returns false when there is nothing at that place.
  remove(field, index, name) {
    const list = field === 'images' || field === 'markers' ? this[field] : this.edits[field]; if (!(index in list)) return false;
    const undo = { name, field, index, edits: this.edits, markers: this.markers, image: null }; this.#dropUndo();
    if (field === 'images') undo.image = this.#model.remove(this.images[index].id);
    else if (field === 'markers') this.markers = this.markers.filter((_, i) => i !== index);
    else this.edits = { ...this.edits, [field]: this.edits[field].filter((_, i) => i !== index) };
    this.#undo = undo; this.dirty = true; this.#onChange({ [this.#part(field)]: true }); return true;
  }
  // Returns what came back, or null.
  undoRemove() {
    const undo = this.#undo; if (!undo) return null; const { name, field, index, image } = undo; this.#undo = null;
    if (image) this.#model.restore(image, index); else { this.edits = undo.edits; this.markers = undo.markers; }
    this.#changed({ [this.#part(field)]: true, ...(field === 'markers' ? { marker: undo.markers[index] } : {}) }); return { name, field, index, image };
  }
  #part(field) { return field === 'cuts' || field === 'covers' ? 'edits' : field; }
  #dropUndo() { if (this.#undo?.image) this.#onRelease(this.#undo.image); this.#undo = null; }
  #changed(parts) { this.#dropUndo(); this.dirty = true; this.#onChange(parts); }

  // ---- Text
  commitOriginal(text) { this.#model.commit(text); this.dirty = true; }
  // Typed text is work even when it is too long to keep.
  setDraft(text) { this.dirty = true; this.#model.setDraft(text); }
  draftFromOriginal() { this.dirty = true; return this.#model.generate(); }
}
