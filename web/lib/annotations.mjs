import { LIMITS } from './domain.mjs';
const TOOLS = new Set(['pen', 'ellipse', 'rectangle', 'arrow', 'cover', 'text']);
const point = p => { if (![p.x, p.y].every(n => Number.isFinite(n) && n >= 0 && n <= 1)) throw new Error('Placera markeringen inom bilden.'); return { x: p.x, y: p.y }; };
export function validateAction(action) {
  if (!TOOLS.has(action.tool)) throw new Error('Välj ett bildverktyg.');
  const points = (action.points ?? []).slice(0, LIMITS.points).map(point);
  if (!points.length) throw new Error('Markeringen saknar position.');
  const text = String(action.text ?? '').slice(0, 200); if (action.tool === 'text' && !text.trim()) throw new Error('Skriv en text först.');
  return { tool: action.tool, points, text, color: /^#[0-9a-f]{6}$/i.test(action.color) ? action.color : '#ef553d', size: Math.max(1, Math.min(30, Number(action.size) || 4)) };
}
// ---- The pen. Windows draws the same curve in PenCurve.cs.
const middle = (a, b) => ({ x: (a.x + b.x) / 2, y: (a.y + b.y) / 2 }), toward = (a, b, share) => ({ x: a.x + (b.x - a.x) * share, y: a.y + (b.y - a.y) * share });
// How far a position moves toward its neighbours. Close together, a sharp turn comes from the rounding to whole pixels. Far apart, it is a corner that the hand meant.
function share(a, b, c) {
  const before = Math.max(.01, Math.hypot(b.x - a.x, b.y - a.y)), after = Math.max(.01, Math.hypot(c.x - b.x, c.y - b.y)), ahead = ((b.x - a.x) * (c.x - b.x) + (b.y - a.y) * (c.y - b.y)) / (before * after);
  return Math.max(0, Math.min(.5, Math.max(3 / (before + after), ahead - .5)));
}
const even = points => points.map((p, i) => i && i < points.length - 1 ? toward(p, middle(points[i - 1], points[i + 1]), share(points[i - 1], p, points[i + 1])) : p);
// A hand-drawn line as Bézier pieces from the first position. Straight lines between the positions would give a visible staircase.
export function penCurve(points) {
  if (points.length < 2) return [];
  const line = even(even(points)), last = line.length - 1; let from = line[0];
  if (last === 1) return [{ a: from, b: line[1], to: line[1] }];
  return line.slice(1, last).map((p, i) => { const to = i + 2 === last ? line[last] : middle(p, line[i + 2]), piece = { a: toward(from, p, 2 / 3), b: toward(to, p, 2 / 3), to }; from = to; return piece; });
}
// The positions of a pen line while the pointer draws it. The newest one follows the pointer until it is a step away from the one before.
export class PenTrail {
  constructor(first, size, step) { this.points = [first]; this.size = size; this.step = step; this.loose = false; }
  add(p) {
    const last = this.points.at(-1); if (p.x === last.x && p.y === last.y) return;
    if (this.loose || this.points.length >= LIMITS.points) this.points[this.points.length - 1] = p; else this.points.push(p);
    const before = this.points.at(-2); this.loose = Math.hypot((p.x - before.x) * this.size.width, (p.y - before.y) * this.size.height) < this.step;
  }
  finish() { return this.loose && this.points.length === 2 ? this.points.slice(0, 1) : this.points; }
}
export function drawAction(ctx, action) {
  const w = ctx.canvas.width, h = ctx.canvas.height, points = action.points.map(p => ({ x: p.x * w, y: p.y * h }));
  const a = points[0], b = points.at(-1), dx = b.x - a.x, dy = b.y - a.y;
  ctx.save(); ctx.globalAlpha = 1; ctx.globalCompositeOperation = 'source-over'; ctx.lineCap = 'round'; ctx.lineJoin = 'round'; ctx.lineWidth = action.size; ctx.strokeStyle = action.color; ctx.fillStyle = action.color;
  if (action.tool === 'cover') { ctx.fillStyle = '#000'; const x = Math.floor(Math.min(a.x, b.x)), y = Math.floor(Math.min(a.y, b.y)); ctx.fillRect(x, y, Math.max(1, Math.ceil(Math.max(a.x, b.x)) - x), Math.max(1, Math.ceil(Math.max(a.y, b.y)) - y)); }
  else if (action.tool === 'text') { ctx.font = `600 ${Math.max(16, action.size * 5)}px "Segoe UI", sans-serif`; ctx.textBaseline = 'top'; ctx.fillText(action.text, a.x, a.y); }
  else { ctx.beginPath(); if (action.tool === 'rectangle') ctx.rect(a.x, a.y, dx, dy); else if (action.tool === 'ellipse') ctx.ellipse((a.x + b.x) / 2, (a.y + b.y) / 2, Math.max(.5, Math.abs(dx) / 2), Math.max(.5, Math.abs(dy) / 2), 0, 0, 2 * Math.PI); else { ctx.moveTo(a.x, a.y); if (action.tool === 'pen') for (const { a: first, b: second, to } of penCurve(points)) ctx.bezierCurveTo(first.x, first.y, second.x, second.y, to.x, to.y); else ctx.lineTo(b.x, b.y); if (points.length === 1) ctx.lineTo(a.x + .1, a.y + .1); } ctx.stroke(); if (action.tool === 'arrow') { const angle = Math.atan2(dy, dx), size = Math.max(12, action.size * 4); ctx.beginPath(); ctx.moveTo(b.x, b.y); ctx.lineTo(b.x - size * Math.cos(angle - .45), b.y - size * Math.sin(angle - .45)); ctx.lineTo(b.x - size * Math.cos(angle + .45), b.y - size * Math.sin(angle + .45)); ctx.closePath(); ctx.fill(); } }
  ctx.restore();
}
// The whole pixels that a marking touches from one of its positions on. A text has no known width, so it takes the whole picture.
function extent({ tool, points, size }, from, width, height) {
  if (tool === 'text') return { left: 0, top: 0, right: width, bottom: height };
  const part = points.slice(from), xs = part.map(p => p.x * width), ys = part.map(p => p.y * height), reach = (tool === 'arrow' ? Math.max(12, size * 4) : 0) + size + 2;
  return { left: Math.max(0, Math.floor(Math.min(...xs) - reach)), top: Math.max(0, Math.floor(Math.min(...ys) - reach)), right: Math.min(width, Math.ceil(Math.max(...xs) + reach)), bottom: Math.min(height, Math.ceil(Math.max(...ys) + reach)) };
}
const joined = (a, b) => ({ left: Math.min(a.left, b.left), top: Math.min(a.top, b.top), right: Math.max(a.right, b.right), bottom: Math.max(a.bottom, b.bottom) });
// The black covers among the marks, from the cropped image to the coordinates of the video.
export function drawnCovers(actions, crop) {
  return actions.filter(a => a.tool === 'cover').map(({ points }) => { const a = points[0], b = points.at(-1); return { x: crop.x + Math.min(a.x, b.x) * crop.width, y: crop.y + Math.min(a.y, b.y) * crop.height, width: Math.abs(b.x - a.x) * crop.width, height: Math.abs(b.y - a.y) * crop.height }; });
}
export class AnnotationModel {
  constructor(base, canvas) { this.base = base; this.canvas = canvas; this.actions = []; this.cursor = 0; this.plate = null; this.drawnPoints = 0; this.drawnArea = null; }
  add(action) { const valid = validateAction(action); if (this.cursor >= LIMITS.actions) throw new Error('Bilden har nått gränsen på 64 markeringar. Ångra en markering först.'); this.actions = this.actions.slice(0, this.cursor); this.actions.push(valid); this.cursor++; this.render(); }
  undo() { if (this.cursor) this.cursor--; this.render(); }
  redo() { if (this.cursor < this.actions.length) this.cursor++; this.render(); }
  render() { const ctx = this.canvas.getContext('2d', { alpha: false }); ctx.drawImage(this.base, 0, 0, this.canvas.width, this.canvas.height); for (const action of this.visible) drawAction(ctx, action); this.releasePlate(); }
  // Shows a marking while it is drawn. The plate holds the picture without it, so a movement redraws only the area that changed.
  preview(action) {
    const valid = validateAction(action), { width, height } = this.canvas, ctx = this.canvas.getContext('2d', { alpha: false });
    if (!this.plate) { this.plate = Object.assign(this.canvas.ownerDocument.createElement('canvas'), { width, height }); this.plate.getContext('2d', { alpha: false }).drawImage(this.canvas, 0, 0); }
    // A new position moves at most the five before it. Everything else in the line stands still.
    const from = valid.tool === 'pen' ? Math.max(0, this.drawnPoints - 6) : 0, now = extent(valid, from, width, height), { left, top, right, bottom } = this.drawnArea ? joined(now, this.drawnArea) : now, w = right - left, h = bottom - top;
    this.drawnPoints = valid.points.length; this.drawnArea = extent(valid, valid.tool === 'pen' ? Math.max(0, this.drawnPoints - 6) : 0, width, height); if (w <= 0 || h <= 0) return;
    ctx.save(); ctx.beginPath(); ctx.rect(left, top, w, h); ctx.clip(); ctx.drawImage(this.plate, left, top, w, h, left, top, w, h); drawAction(ctx, valid); ctx.restore();
  }
  releasePlate() { if (this.plate) this.plate.width = this.plate.height = 1; this.plate = null; this.drawnPoints = 0; this.drawnArea = null; }
  get visible() { return this.actions.slice(0, this.cursor); }
  async flatten() { this.render(); return canvasBlob(this.canvas); }
  dispose() { this.releasePlate(); this.base.close?.(); this.actions = []; this.base = null; }
}
export function canvasBlob(canvas) { return new Promise((resolve, reject) => canvas.toBlob(blob => blob ? resolve(blob) : reject(new Error('Bilden kunde inte skapas.')), 'image/png')); }
