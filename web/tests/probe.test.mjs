import test from 'node:test';
import assert from 'node:assert/strict';
import { assertRemovedTone } from './probe-media.mjs';

const RATE = 48000, tone = hz => i => .125 * Math.sin(2 * Math.PI * hz * i / RATE);
// 1.5 s of 440 Hz and 1.5 s of 880 Hz, as in the edited proof file, with leak ms of the removed 660 Hz between them.
function edited(leak) { const cut = 1.5 * RATE, end = cut + leak * RATE / 1000; return new Float32Array(3 * RATE).map((_, i) => (i < cut ? tone(440) : i < end ? tone(660) : tone(880))(i)); }
test('the proof hears a short burst of removed sound at a cut', () => {
  assert.doesNotThrow(() => assertRemovedTone(edited(0)));
  for (const leak of [10, 20, 100, 400]) assert.throws(() => assertRemovedTone(edited(leak)), /Removed sound leaked/, `${leak} ms`);
});
