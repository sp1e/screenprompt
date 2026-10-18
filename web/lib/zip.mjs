const encoder = new TextEncoder();
const table = Array.from({ length: 256 }, (_, n) => { for (let i = 0; i < 8; i++) n = n & 1 ? 0xedb88320 ^ (n >>> 1) : n >>> 1; return n >>> 0; });
export function crc32(bytes) { let crc = 0xffffffff; for (const byte of bytes) crc = table[(crc ^ byte) & 255] ^ (crc >>> 8); return (crc ^ 0xffffffff) >>> 0; }
function record(length, values) { const bytes = new Uint8Array(length), view = new DataView(bytes.buffer); for (const [offset, value, width] of values) width === 2 ? view.setUint16(offset, value, true) : view.setUint32(offset, value, true); return bytes; }
export async function promptZip(draft, images) {
  const entries = [{ name: 'prompt.txt', blob: new Blob([draft], { type: 'text/plain;charset=utf-8' }) }, ...images.map((image, i) => ({ name: `bild-${String(i + 1).padStart(2, '0')}.png`, blob: image.blob }))];
  const parts = [], central = []; let offset = 0, centralSize = 0;
  for (const entry of entries) {
    const name = encoder.encode(entry.name), bytes = new Uint8Array(await entry.blob.arrayBuffer()), crc = crc32(bytes);
    const header = record(30, [[0, 0x04034b50], [4, 20, 2], [6, 0x0800, 2], [8, 0, 2], [14, crc], [18, bytes.length], [22, bytes.length], [26, name.length, 2]]);
    const directory = record(46, [[0, 0x02014b50], [4, 20, 2], [6, 20, 2], [8, 0x0800, 2], [10, 0, 2], [16, crc], [20, bytes.length], [24, bytes.length], [28, name.length, 2], [42, offset]]);
    parts.push(header, name, bytes); central.push(directory, name); offset += header.length + name.length + bytes.length; centralSize += directory.length + name.length;
  }
  return new Blob([...parts, ...central, record(22, [[0, 0x06054b50], [8, entries.length, 2], [10, entries.length, 2], [12, centralSize], [16, offset]])], { type: 'application/zip' });
}
