// Every sound on the page, made from scratch: short resonances, filtered noise and gliding tones. Nothing here needs a
// browser, so the sounds can be rendered and measured outside it. What each one is for is in site/SOUND.md.
export const RATE = 44100;

/** Everything with a pitch is in E-flat, so it fits together. The mess is the part that doesn't. */
const Eb4 = 311.13, G4 = 392, Bb4 = 466.16, Eb5 = 622.25, Bb5 = 932.33;
/** Steps of a happy scale, in semitones. */
export const SCALE = [0, 2, 4, 7, 9, 12];
/** How many samples a loop skips when it starts over. */
export const SEAM = 2000;
export const semitones = (n: number) => 2 ** (n / 12);

/** One sound being put together. Times are in milliseconds; a part has all but died away after its `ms`. */
function sketch(length: number, seed: number) {
  const size = Math.round((length / 1000) * RATE), data = new Float32Array(size);
  let state = (seed + 1) * 0x9e3779b9;
  const random = () => {
    state = (state + 0x6d2b79f5) | 0;
    let t = Math.imul(state ^ (state >>> 15), 1 | state);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
  /** A value that differs a little in every take, by up to `part` of itself. */
  const about = (value: number, part = 0.025) => value * (1 + (random() * 2 - 1) * part);
  const from = (at: number) => Math.round((at / 1000) * RATE);

  /** Something struck that rings at one pitch, gliding from `hz` to `to`. */
  const ring = (hz: number, ms: number, gain: number, at = 0, to = hz, attack = 0.6) => {
    const start = from(at), glide = ms / 3000;
    let phase = 0;
    for (let i = start; i < size; i++) {
      const t = (i - start) / RATE, fade = Math.exp((-4.5 * t * 1000) / ms);
      if (fade < 0.0005) break;
      phase += (2 * Math.PI * (to + (hz - to) * Math.exp(-t / glide))) / RATE;
      data[i] += Math.sin(phase) * fade * gain * Math.min(1, (t * 1000) / attack);
    }
  };
  /** Something heavy. The overtones carry it on laptops and phones, whose speakers play next to nothing below 200 Hz. */
  const body = (hz: number, ms: number, gain: number, at = 0, to = hz) => {
    ring(hz, ms, gain * 0.8, at, to);
    ring(hz * 2.1, ms * 0.75, gain * 0.55, at, to * 2.1);
    ring(hz * 3.3, ms * 0.45, gain * 0.26, at, to * 3.3);
  };
  /** A burst of noise between two frequencies: contact, air and friction. */
  const noise = (low: number, high: number, ms: number, gain: number, at = 0, shape: (t: number) => number = (t) => Math.exp(-4.5 * t)) => {
    const start = from(at), end = Math.min(size, start + from(ms * 1.3));
    const a = 1 - Math.exp((-2 * Math.PI * high) / RATE), b = 1 - Math.exp((-2 * Math.PI * low) / RATE);
    let l1 = 0, l2 = 0, h1 = 0, h2 = 0;
    // Narrow bands let less through, so they get more to start with
    const boost = Math.sqrt(RATE / 2 / (high - low));
    for (let i = start; i < end; i++) {
      l1 += a * (random() * 2 - 1 - l1);
      l2 += a * (l1 - l2);
      h1 += b * (l2 - h1);
      h2 += b * (l2 - h1 - h2);
      const t = ((i - start) / RATE) * (1000 / ms);
      data[i] += (l2 - h1 - h2) * Math.max(0, shape(t)) * gain * boost * Math.min(1, (i - start) / 12);
    }
  };
  /** A soft mallet on a wooden bar. */
  const mallet = (hz: number, ms: number, gain: number, at = 0) => {
    ring(hz, ms, gain, at, hz, 2);
    ring(hz * 2, ms * 0.6, gain * 0.28, at, hz * 2, 1.5);
    ring(hz * 3.93, ms * 0.3, gain * 0.16, at, hz * 3.93, 1);
    noise(300, 1800, 7, gain * 0.25, at);
  };
  /** A small hard part meeting another one. */
  const click = (gain: number, at = 0, hz = 1900) => {
    noise(1400, 7000, 3, gain, at);
    ring(about(hz), 20, gain * 0.45, at);
    ring(about(hz * 1.72), 12, gain * 0.25, at);
  };
  /** A few early echoes, so it sounds like it's in a room and not inside your head. */
  const room = (amount: number, ms = 70) => {
    const dry = data.slice();
    for (let k = 0; k < 36; k++) {
      const part = (k + random()) / 36, lag = from(5 + part * ms), gain = (random() < 0.5 ? -1 : 1) * amount * (1 - part) ** 2;
      for (let i = lag; i < size; i++) data[i] += dry[i - lag] * gain;
    }
  };
  /** Sets the loudest point, and lets the end fade so it can't click. */
  const finish = (peak: number, loops: boolean) => {
    let most = 0;
    for (const v of data) most = Math.max(most, Math.abs(v));
    const tail = Math.min(size, from(8));
    for (let i = 0; i < size; i++) data[i] *= (peak / most) * (loops ? 1 : Math.min(1, (size - 1 - i) / tail));
    return data;
  };
  return { data, size, random, about, ring, body, noise, mallet, click, room, finish };
}
type Sketch = ReturnType<typeof sketch>;

/** How long each sound is, how loud its loudest point is, and how it's made. */
const recipes = {
  // --- The glass and the lock ---
  /** A fingertip on thick glass. Short, or it turns into a wine glass. */
  tap: [170, 0.42, (s) => {
    s.noise(1500, 7000, 2.5, 0.7);
    for (const [hz, ms, gain] of [[190, 60, 0.4], [420, 90, 0.6], [1130, 50, 0.36], [2270, 30, 0.2], [3640, 15, 0.1]]) s.ring(s.about(hz), ms, gain);
    s.room(0.07);
  }],
  /** The lock's answer: two muted notes going down. */
  no: [300, 0.34, (s) => {
    s.mallet(G4, 85, 0.8);
    s.ring(G4 / 2, 85, 0.45, 0);
    s.mallet(Eb4, 125, 1, 92);
    s.ring(Eb4 / 2, 125, 0.55, 92);
    s.room(0.05);
  }],
  /** One pin of the lock lifting. Played six times while the ring fills, each a little higher. */
  pin: [90, 0.26, (s) => {
    s.noise(1500, 8000, 4, 0.6);
    for (const [hz, ms, gain] of [[1800, 27, 0.5], [3100, 20, 0.3], [4700, 12, 0.14], [260, 40, 0.45]]) s.ring(s.about(hz, 0.01), ms, gain);
    s.room(0.05, 40);
  }],
  /** The pins drop back: let go too early. */
  slip: [140, 0.3, (s) => {
    s.click(0.4, 0, 1300);
    s.ring(230, 75, 1, 4, 170);
    s.ring(460, 40, 0.3, 4, 340);
    s.room(0.05, 40);
  }],
  /** The lock opens. */
  latch: [900, 0.42, (s) => {
    s.click(0.8, 0, 1500);
    s.body(165, 70, 0.9, 2, 115);
    s.click(1, 48, 2100);
    s.ring(290, 50, 0.5, 48);
    s.mallet(Eb4, 620, 0.55, 90);
    s.mallet(Bb4, 620, 0.5, 150);
    s.mallet(Eb5, 560, 0.32, 210);
    s.room(0.08, 110);
  }],
  /** The lock shuts, with everybody thrown back against the glass underneath. The heaviest sound here. */
  clunk: [320, 0.72, (s) => {
    s.click(0.7, 0, 1350);
    s.body(160, 130, 1.25, 0, 92);
    s.ring(236, 95, 0.75, 1, 218);
    s.ring(352, 70, 0.5, 1);
    s.click(0.55, 46, 1750);
    s.ring(205, 80, 0.5, 46);
    s.noise(120, 700, 90, 0.35, 8);
    s.room(0.06, 60);
  }],
  /** The work carries on: the lock's two notes turned around, going up, over two keystrokes. */
  carryOn: [900, 0.3, (s) => {
    s.click(0.16, 0, 1700);
    s.click(0.13, 95, 1850);
    s.mallet(Eb4, 420, 0.8, 230);
    s.mallet(G4, 560, 0.85, 350);
    s.room(0.08, 100);
  }],

  // --- Buttons and links ---
  press: [130, 0.45, (s) => {
    s.click(0.45, 0, 1100);
    s.body(215, 65, 1, 0, 140);
    s.ring(430, 35, 0.4);
    s.room(0.04, 40);
  }],
  tick: [60, 0.16, (s) => {
    s.noise(1200, 5000, 3, 0.5);
    s.ring(s.about(980), 24, 0.6);
    s.ring(s.about(2150), 12, 0.25);
  }],
  on: [620, 0.28, (s) => {
    s.mallet(Bb4, 240, 0.7);
    s.mallet(Eb5, 420, 0.8, 95);
    s.room(0.08, 90);
  }],
  /** Lock it turns up: one clear note over the din. */
  offer: [950, 0.36, (s) => {
    s.mallet(Eb5, 800, 0.9);
    s.mallet(Bb5, 620, 0.5, 4);
    s.room(0.08, 110);
  }],

  // --- Touches ---
  paw: [130, 0.5, (s) => {
    s.noise(200, 1100, 14, 0.5);
    s.body(s.about(215), 75, 1, 0, 140);
    // The claws arrive just after the pad
    for (let i = 0; i < 3; i++) s.noise(2800, 6500, 2.5, 0.09 + s.random() * 0.08, 5 + i * 4 + s.random() * 4);
    s.room(0.05, 50);
  }],
  slap: [170, 0.5, (s) => {
    s.noise(450, 2600, 26, 0.95);
    s.ring(s.about(315), 65, 0.7, 0, 270);
    s.ring(s.about(640), 38, 0.35);
    s.room(0.07, 60);
  }],
  finger: [120, 0.42, (s) => {
    s.noise(900, 4200, 4, 0.6);
    for (const [hz, ms, gain] of [[260, 50, 0.6], [560, 48, 0.55], [1380, 26, 0.24]]) s.ring(s.about(hz), ms, gain);
    s.room(0.05, 50);
  }],
  peck: [80, 0.34, (s) => {
    s.noise(2000, 6500, 2.5, 0.8);
    for (const [hz, ms, gain] of [[760, 22, 0.4], [2100, 20, 0.45], [3350, 12, 0.22]]) s.ring(s.about(hz), ms, gain);
    s.room(0.05, 40);
  }],
  /** A cat's weight arriving on a keyboard. */
  land: [260, 0.6, (s) => {
    s.body(170, 125, 1.1, 0, 98);
    s.noise(150, 800, 40, 0.5);
    for (let i = 0; i < 6; i++) s.click(0.12 + s.random() * 0.16, 2 + i * 13 + s.random() * 9, 1500 + s.random() * 900);
    s.room(0.05, 60);
  }],
  step: [110, 0.4, (s) => {
    s.noise(500, 2000, 7, 0.45);
    s.body(s.about(180), 60, 1, 0, 120);
    s.noise(700, 2600, 5, 0.2, 38);
    s.room(0.06, 60);
  }],
  flap: [190, 0.3, (s) => {
    s.noise(220, 1000, 130, 1, 0, (t) => (t < 1 ? Math.sin(Math.PI * t ** 0.6) ** 2 : 0));
    s.noise(1400, 3600, 60, 0.16, 22, (t) => (t < 1 ? Math.sin(Math.PI * t) ** 2 : 0));
  }],

  // --- The mess ---
  /** Somebody looks round the corner, or a pop-up opens under the visitor's click. */
  pop: [110, 0.34, (s) => {
    s.ring(560, 62, 1, 0, 640, 1.5);
    s.ring(1120, 26, 0.22, 0, 1280);
    s.noise(600, 2600, 4, 0.3);
    s.room(0.05, 40);
  }],
  keys: [230, 0.36, (s) => {
    for (let i = 0; i < 5; i++) {
      const at = i * 31 + s.random() * 16;
      s.click(0.45 + s.random() * 0.4, at, 1500 + s.random() * 1100);
      s.ring(s.about(330, 0.12), 22, 0.35, at);
    }
    s.room(0.04, 40);
  }],
  send: [140, 0.3, (s) => {
    s.ring(390, 45, 0.8, 0, 470, 2);
    s.ring(585, 65, 0.9, 42, 700, 2);
    s.room(0.05, 50);
  }],
  /** An error, thrown by a computer with a cold. */
  bonk: [230, 0.34, (s) => {
    for (const [n, gain] of [[1, 1], [2, 0.5], [3, 0.55], [5, 0.2]]) { s.ring(s.about(208, 0.01) * n, 150, gain, 0, 196 * n, 2); s.ring(221 * n, 130, gain * 0.5, 0, 207 * n, 2); }
    s.noise(400, 1800, 9, 0.4);
  }],
  thud: [210, 0.55, (s) => {
    s.noise(160, 900, 45, 0.6);
    s.body(s.about(180), 120, 1, 0, 110);
    s.room(0.06, 60);
  }],
  ding: [330, 0.2, (s) => {
    for (const [hz, ms, gain] of [[1660, 210, 0.7], [2217, 170, 0.45], [4480, 45, 0.1]]) s.ring(s.about(hz, 0.02), ms, gain, 0, undefined, 1.5);
    s.noise(1500, 5000, 3, 0.2);
  }],
  /** The video changes channel, heard through a small speaker. */
  zap: [190, 0.4, (s) => {
    s.noise(450, 2600, 26, 0.9);
    s.ring(s.about(315), 60, 0.7, 0, 270);
    s.noise(700, 2400, 85, 0.3, 45, (t) => (t < 1 ? 0.7 + 0.3 * Math.sin(t * 40) : 0));
    s.room(0.05, 50);
  }],
  /** A goose, not a car: two throaty halves, the second one lower. */
  honk: [330, 0.42, (s) => {
    for (const [at, ms, from, to] of [[0, 110, 285, 300], [135, 180, 262, 222]]) {
      const start = Math.round((at / 1000) * RATE), count = Math.round((ms / 1000) * RATE);
      let phase = 0;
      for (let i = 0; i < count && start + i < s.size; i++) {
        const t = i / count, hz = from + (to - from) * t + Math.sin(t * ms * 0.24) * 5;
        phase += (2 * Math.PI * hz) / RATE;
        let v = 0;
        for (let n = 1; n <= 14; n++) {
          const f = n * hz, throat = Math.exp(-(((f - 720) / 210) ** 2)) + 0.75 * Math.exp(-(((f - 1180) / 240) ** 2)) + 0.16 * Math.exp(-(((f - 2500) / 500) ** 2)) + 0.05;
          v += (Math.sin(phase * n) / n ** 0.5) * throat;
        }
        s.data[start + i] += v * Math.min(1, i / 300) * Math.min(1, (count - i) / 900) * (0.9 + 0.1 * Math.sin(phase / 2));
      }
    }
    s.room(0.08, 70);
  }],
  /** The agent runs out of breath. */
  powerDown: [720, 0.4, (s) => {
    let phase = 0;
    for (let i = 0; i < s.size; i++) {
      const t = i / s.size;
      phase += (2 * Math.PI * (540 * (1 - t) ** 1.9 + 62)) / RATE;
      const wave = Math.sin(phase) + 0.42 * Math.sin(phase * 2) * (1 - t) + 0.25 * Math.sin(phase * 3) * (1 - t) ** 2;
      s.data[i] += wave * (1 - t) ** 1.1 * Math.min(1, i / 200);
    }
    s.click(0.5, 0, 1200);
  }],
  /** Nine pop-ups, 80 ms apart, as one gesture that swells. */
  pile: [940, 0.5, (s) => {
    for (let i = 0; i < 9; i++) {
      const hz = Eb4 * semitones(SCALE[i % 6] + (i > 5 ? 12 : 0)), swell = 0.35 + i * 0.075;
      s.ring(hz * 0.9, 75, swell, i * 80, hz, 1.5);
      s.noise(500, 2800, 6, swell * 0.5, i * 80);
    }
    s.noise(300, 1800, 740, 0.22, 0, (t) => (t < 1 ? t * t : 0));
    s.room(0.06, 60);
  }],
  /** A tape winding back. Loops, and the player speeds it up. */
  tape: [1000, 0.3, (s) => {
    s.noise(600, 2600, 1000, 0.16, 0, () => 1);
    let phase = 0;
    for (let i = 0; i < s.size; i++) {
      // Every wobble fits the second a whole number of times, so it goes round evenly
      const t = i / s.size, w = 2 * Math.PI * t;
      const wobble = Math.sin(w * 13) + 0.5 * Math.sin(w * 7 + 1) + 0.35 * Math.sin(w * 29);
      phase += (2 * Math.PI * (1150 + 330 * wobble)) / RATE;
      s.data[i] = s.data[i] * (0.65 + 0.35 * Math.sin(w * 13 + 2)) + (Math.sin(phase) + 0.3 * Math.sin(phase * 2)) * 0.3 * (0.55 + 0.45 * Math.sin(w * 11));
    }
    // The end turns into the start, which the loop then skips
    for (let i = 0; i < SEAM; i++) s.data[s.size - SEAM + i] = s.data[s.size - SEAM + i] * (1 - i / SEAM) + s.data[i] * (i / SEAM);
  }],
} satisfies Record<string, [length: number, peak: number, make: (s: Sketch) => void]>;

export type Sound = keyof typeof recipes;
export const SOUNDS = Object.keys(recipes) as Sound[];

/** Renders a sound. Every take comes out slightly different. */
export function render(name: Sound, take = 0): Float32Array {
  const [length, peak, make] = recipes[name] as [number, number, (s: Sketch) => void];
  const s = sketch(length, take * 101 + SOUNDS.indexOf(name) * 7);
  make(s);
  return s.finish(peak, name === 'tape');
}
