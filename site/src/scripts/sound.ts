// Plays the sounds and decides who gets heard. The visitor always does, at once. The six visitors on stage are quieter, take
// turns so they never turn into a rattle, and fall silent when nobody is playing along. The ideas behind it are in site/SOUND.md.
import type { Name } from './desk';
import { RATE, render, SCALE, SEAM, semitones, type Sound } from './synth';

/** A press that wakes the sound up plays this late at most. Any later and it wouldn't feel like the press any more. */
const LATE = 250;
/** How long the locked show can be heard after the visitor last did something, and how much of that it takes to fade. */
const AUDIENCE = 20000, FADE = 6000;
/** Nothing has played for this long: let the computer's sound system rest. */
const REST = 30000;
/** The most that can sound at once from everyone on stage. */
const CROWD = 5;
/** What each of them sounds like on the glass while it's locked, and how loud and high. */
const touches: Record<Name, [sound: Sound, gain: number, rate: number]> = {
  cat: ['paw', 0.8, 1.2], dog: ['paw', 1, 0.9], toddler: ['slap', 0.9, 1], friend: ['finger', 0.8, 1.12], coworker: ['finger', 1.1, 0.88], parrot: ['peck', 1, 1],
};
/** And what their touches do once it's unlocked. */
const messes: Record<Name, [sound: Sound, gain: number, rate: number]> = {
  cat: ['keys', 1, 1], dog: ['thud', 1, 1], toddler: ['zap', 0.9, 1], friend: ['send', 0.9, 1], coworker: ['bonk', 0.7, 1], parrot: ['ding', 0.9, 1],
};

/** onStage: it's part of the show, so it goes quiet when the show is paused. */
interface Options { x?: number; gain?: number; rate?: number; delay?: number; late?: number; loop?: boolean; onStage?: boolean }
type Voice = { stop: (ms?: number) => void; speed: (rate: number, seconds: number) => void };
type Scene = 'locked' | 'open' | 'offer' | 'quiet';

const KEY = 'clearlock-sound';
const remembered = () => { try { return localStorage.getItem(KEY) !== 'off'; } catch { return true; } };

function createSound() {
  let allowed = remembered(), context: AudioContext | undefined, you: GainNode, stage: GainNode, master: GainNode;
  /** True once something has been heard. Until then browsers keep the page silent, and the button says so. */
  let alive = false, resting = 0, changed = () => {};
  let scene: Scene = 'locked', since = 0, engaged = -Infinity, last = -Infinity;
  const heard = new Map<Name, number>(), voices = new Set<Voice>(), crowd = new Set<Voice>();

  // Two takes of every sound, made once. None of this needs the browser's permission, so it's done before the first press.
  const takes = new Map<string, AudioBuffer>();
  let turn = 0;
  const buffer = (name: Sound, take = turn++ % 2) => {
    const key = name + take;
    let made = takes.get(key);
    if (!made) {
      const data = render(name, take);
      made = new AudioBuffer({ length: data.length, sampleRate: RATE });
      made.copyToChannel(data as Float32Array<ArrayBuffer>, 0);
      takes.set(key, made);
    }
    return made;
  };
  /** Makes sounds ahead of time, one per idle moment, the ones for the first press first. */
  const prepare = (names: Sound[]) => {
    const queue = names.flatMap((name) => [0, 1].map((take) => [name, take] as const));
    const idle = window.requestIdleCallback ?? ((run: () => void) => setTimeout(run, 60));
    const next = () => {
      const job = queue.shift();
      if (!job) return;
      buffer(...job);
      idle(next);
    };
    idle(next);
  };

  const open = () => {
    context = new AudioContext({ latencyHint: 'interactive' });
    master = new GainNode(context);
    // Straight through until it gets loud, then it bends instead of breaking
    const curve = Float32Array.from({ length: 2049 }, (_, i) => {
      const v = (i / 1024 - 1) * 2, size = Math.abs(v);
      return Math.sign(v) * (size < 0.6 ? size : 0.6 + 0.3 * Math.tanh((size - 0.6) / 0.3));
    });
    const before = new GainNode(context, { gain: 0.5 }), soft = new WaveShaperNode(context, { curve });
    master.connect(before).connect(soft).connect(context.destination);
    you = new GainNode(context, { gain: 0.9 });
    stage = new GainNode(context);
    you.connect(master);
    stage.connect(master);
  };
  /** Browsers only allow sound after a press, so every press asks. */
  const wake = () => {
    if (!allowed || document.hidden) return;
    if (!context) open();
    rest();
    if (context!.state !== 'running') return context!.resume().catch(() => {});
  };
  const rest = () => {
    clearTimeout(resting);
    resting = window.setTimeout(() => context?.suspend(), REST);
  };

  const sing = (name: Sound, bus: GainNode, { x = 50, gain = 1, rate = 1, delay = 0, loop = false }: Options): Voice => {
    const at = context!.currentTime + delay / 1000;
    const source = new AudioBufferSourceNode(context!, { buffer: buffer(name), playbackRate: rate, loop, loopStart: loop ? SEAM / RATE : 0 });
    const level = new GainNode(context!, { gain });
    const place = new StereoPannerNode(context!, { pan: Math.max(-0.35, Math.min(0.35, (x - 50) / 130)) });
    source.connect(level).connect(place).connect(bus);
    source.start(at);
    if (import.meta.env.DEV) performance.mark(`sound:${name}`, { detail: { gain, rate, x, delay, bus: bus === you ? 'you' : 'stage' } });
    const voice: Voice = {
      stop(ms = 15) {
        const now = context!.currentTime;
        level.gain.setValueAtTime(gain, now);
        level.gain.linearRampToValueAtTime(0, now + ms / 1000);
        // One that's still to come is called off
        source.stop(at > now ? now : now + ms / 1000);
      },
      speed(to, seconds) {
        source.playbackRate.setValueAtTime(rate, context!.currentTime);
        source.playbackRate.linearRampToValueAtTime(to, context!.currentTime + seconds);
      },
    };
    voices.add(voice);
    source.onended = () => { voices.delete(voice); crowd.delete(voice); };
    rest();
    if (!alive) { alive = true; changed(); }
    return voice;
  };
  /** Plays when it can: right away, or once the browser has woken up, if that isn't too late. */
  const play = (name: Sound, options: Options = {}): Voice => {
    let voice: Voice | undefined, dropped = false;
    const asked = performance.now(), { delay = 0, late = LATE } = options;
    const start = (waited: number) => {
      if (dropped || !allowed || waited > late + delay) return;
      voice = sing(name, options.onStage ? stage : you, { ...options, delay: Math.max(0, delay - waited) });
    };
    const woken = wake();
    if (context?.state === 'running') start(0);
    else woken?.then(() => context?.state === 'running' && start(performance.now() - asked));
    return { stop: (ms) => { dropped = true; voice?.stop(ms); }, speed: (rate, seconds) => voice?.speed(rate, seconds) };
  };
  /** From the stage: only if the sound is already awake, and never late. */
  const perform = (name: Sound, options: Options) => {
    if (!allowed || context?.state !== 'running' || document.hidden) return;
    const voice = sing(name, stage, { ...options, rate: (options.rate ?? 1) * (0.97 + Math.random() * 0.06) });
    crowd.add(voice);
  };
  /** How much of the locked show can be heard: all of it just after the visitor did something, then less and less. */
  const audience = () => (scene === 'locked' ? Math.max(0, Math.min(1, (AUDIENCE - (performance.now() - engaged)) / FADE)) * 0.42 : scene === 'quiet' ? 0 : 1);

  // Mouse presses and keys count as permission when they start, but fingers only when they lift, so all of them ask
  for (const type of ['pointerdown', 'pointerup', 'touchend', 'keydown']) document.addEventListener(type, () => void wake(), { capture: true, passive: true });
  // A pointer on the move may be about to press, and waking up takes a moment
  document.addEventListener('pointermove', () => { if (alive && context?.state === 'suspended') wake(); }, { passive: true });
  document.addEventListener('visibilitychange', () => {
    if (!context) return;
    if (document.hidden) context.suspend();
    else if (alive) wake();
  });
  prepare(['tap', 'no', 'pin', 'slip', 'latch', 'clunk', 'press', 'tick', 'on', 'pop', 'paw', 'finger', 'slap', 'peck', 'land', 'step', 'flap', 'keys', 'send', 'bonk', 'thud', 'ding', 'zap', 'honk', 'powerDown', 'pile', 'offer', 'tape', 'carryOn']);

  let refusals = 0, refused = 0, clicks = 0;
  return {
    /** Something the visitor did, or something big enough to always be heard. */
    play,
    /** The visitor is playing along, so the show can be heard for a while. */
    engage: () => void (engaged = performance.now()),
    /** What's going on, which decides how crowded it may get. */
    scene(now: Scene) {
      scene = now;
      since = performance.now();
      last = -Infinity;
      heard.clear();
      clicks = 0;
      // A moment later when it gets louder again, so what was just cut off isn't heard coming back
      if (now === 'offer' && context) stage.gain.setTargetAtTime(0.25, context.currentTime, 0.06);
      else if (context) stage.gain.setTargetAtTime(1, context.currentTime + 0.03, 0.01);
    },
    /** The visitor taps the glass. The lock answers the first few times, then only again after a break. */
    knock(x: number, far: number) {
      const now = performance.now();
      if (now - refused > 5000) refusals = 0;
      refused = now;
      play('tap', { x, rate: 0.95 + far * 0.1 });
      if (refusals++ < 3) play('no', { gain: 0.8, delay: 55 });
    },
    /** The visitor makes a mess too: up the scale, then round and round at the top. */
    click(x: number) {
      play('pop', { x, rate: semitones(clicks < 5 ? SCALE[clicks] : SCALE[3 + (clicks % 3)]) });
      clicks++;
    },
    /** Somebody touches the locked glass. The lock answers once per visit. */
    touch(name: Name, x: number, first: boolean) {
      const share = audience(), [sound, gain, rate] = touches[name];
      if (!share) return;
      perform(sound, { x, gain: gain * share, rate });
      if (first) perform('no', { x: 50, gain: 0.6 * share, delay: 60 });
    },
    /** Steps, wings and landings. */
    move(sound: Sound, x: number, gain = 1, rate = 1) {
      const share = audience();
      if (share) perform(sound, { x, gain: gain * share, rate });
    },
    /** One of six heads turns up, each a note higher than the one before. */
    peek: (x: number, order: number) => perform('pop', { x, gain: 0.55, rate: semitones(SCALE[order]) * 0.9 }),
    /** Somebody does damage. It starts out sparse and fills up, but what doesn't fit isn't played at all. */
    mess(name: Name, x: number) {
      const now = performance.now();
      const full = Math.min(1, (now - since) / 6000), apart = scene === 'offer' ? 340 : 180 - 125 * full;
      if (now - last < apart || now - (heard.get(name) ?? -Infinity) < 240 || crowd.size >= CROWD) return;
      last = now;
      heard.set(name, now);
      const [sound, gain, rate] = messes[name];
      // And it gets louder, up to the moment Lock it appears
      perform(sound, { x, gain: gain * (0.85 + full * 0.55), rate });
    },
    /** The glass comes down: whatever was sounding stops. */
    cut: () => voices.forEach((voice) => voice.stop(15)),
    /** The show is paused, so it goes quiet, and comes back with it. */
    hush: (yes: boolean) => context && stage.gain.setTargetAtTime(yes ? 0 : scene === 'offer' ? 0.25 : 1, context.currentTime, 0.02),
    /** Hooks up the button. It's only on while there's really something to hear. */
    button(toggle: HTMLElement) {
      changed = () => toggle.setAttribute('aria-pressed', String(allowed && alive));
      toggle.addEventListener('click', () => {
        const on = !(allowed && alive);
        allowed = on;
        try { localStorage.setItem(KEY, on ? 'on' : 'off'); } catch {}
        if (on) {
          engaged = performance.now();
          if (context) master.gain.setTargetAtTime(1, context.currentTime, 0.005);
          play('on', { late: 1000 });
        } else if (context) {
          master.gain.setTargetAtTime(0, context.currentTime, 0.01);
          const quiet = context;
          setTimeout(() => allowed || quiet.suspend(), 80);
        }
        changed();
      });
      changed();
    },
  };
}
/** One for the whole page, made the first time it's asked for. */
let shared: ReturnType<typeof createSound> | undefined;
export const getSound = () => (shared ??= createSound());
