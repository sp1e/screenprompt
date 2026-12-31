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
export function drawAction(ctx, action) {
  const w = ctx.canvas.width, h = ctx.canvas.height, points = action.points.map(p => ({ x: p.x * w, y: p.y * h }));
  const a = points[0], b = points.at(-1), dx = b.x - a.x, dy = b.y - a.y;
  ctx.save(); ctx.globalAlpha = 1; ctx.globalCompositeOperation = 'source-over'; ctx.lineCap = 'round'; ctx.lineJoin = 'round'; ctx.lineWidth = action.size; ctx.strokeStyle = action.color; ctx.fillStyle = action.color;
  if (action.tool === 'cover') { ctx.fillStyle = '#000'; const x = Math.floor(Math.min(a.x, b.x)), y = Math.floor(Math.min(a.y, b.y)); ctx.fillRect(x, y, Math.max(1, Math.ceil(Math.max(a.x, b.x)) - x), Math.max(1, Math.ceil(Math.max(a.y, b.y)) - y)); }
  else if (action.tool === 'text') { ctx.font = `600 ${Math.max(16, action.size * 5)}px "Segoe UI", sans-serif`; ctx.textBaseline = 'top'; ctx.fillText(action.text, a.x, a.y); }
  else { ctx.beginPath(); if (action.tool === 'rectangle') ctx.rect(a.x, a.y, dx, dy); else if (action.tool === 'ellipse') ctx.ellipse((a.x + b.x) / 2, (a.y + b.y) / 2, Math.max(.5, Math.abs(dx) / 2), Math.max(.5, Math.abs(dy) / 2), 0, 0, 2 * Math.PI); else { ctx.moveTo(a.x, a.y); for (const p of points.slice(1)) ctx.lineTo(p.x, p.y); if (points.length === 1) ctx.lineTo(a.x + .1, a.y + .1); } ctx.stroke(); if (action.tool === 'arrow') { const angle = Math.atan2(dy, dx), size = Math.max(12, action.size * 4); ctx.beginPath(); ctx.moveTo(b.x, b.y); ctx.lineTo(b.x - size * Math.cos(angle - .45), b.y - size * Math.sin(angle - .45)); ctx.lineTo(b.x - size * Math.cos(angle + .45), b.y - size * Math.sin(angle + .45)); ctx.closePath(); ctx.fill(); } }
  ctx.restore();
}
// The black covers among the marks, from the cropped image to the coordinates of the video.
export function drawnCovers(actions, crop) {
  return actions.filter(a => a.tool === 'cover').map(({ points }) => { const a = points[0], b = points.at(-1); return { x: crop.x + Math.min(a.x, b.x) * crop.width, y: crop.y + Math.min(a.y, b.y) * crop.height, width: Math.abs(b.x - a.x) * crop.width, height: Math.abs(b.y - a.y) * crop.height }; });
}
export class AnnotationModel {
  constructor(base, canvas) { this.base = base; this.canvas = canvas; this.actions = []; this.cursor = 0; }
  add(action) { const valid = validateAction(action); if (this.cursor >= LIMITS.actions) throw new Error('Bilden har nått gränsen på 64 markeringar. Ångra en markering först.'); this.actions = this.actions.slice(0, this.cursor); this.actions.push(valid); this.cursor++; this.render(); }
  undo() { if (this.cursor) this.cursor--; this.render(); }
  redo() { if (this.cursor < this.actions.length) this.cursor++; this.render(); }
  render(preview) { const ctx = this.canvas.getContext('2d', { alpha: false }); ctx.drawImage(this.base, 0, 0, this.canvas.width, this.canvas.height); for (const action of this.visible) drawAction(ctx, action); if (preview) drawAction(ctx, validateAction(preview)); }
  get visible() { return this.actions.slice(0, this.cursor); }
  async flatten() { this.render(); return canvasBlob(this.canvas); }
  dispose() { this.base.close?.(); this.actions = []; this.base = null; }
}
export function canvasBlob(canvas) { return new Promise((resolve, reject) => canvas.toBlob(blob => blob ? resolve(blob) : reject(new Error('Bilden kunde inte skapas.')), 'image/png')); }
