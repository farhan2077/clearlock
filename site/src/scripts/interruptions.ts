// Plays the interruptions one after another, in random order, forever. Holding the fingerprint unlocks the laptop: then
// everyone gets at it at once, until it's locked again and the screen rewinds.
// Every wait is itself an animation, so pausing the page's animations pauses the whole show, and cancelling them ends it.
import { type Actor, both, cast, into, mob, out, RAISED, REST, spree, tall, TOUCH } from './cast';
import { type Name, startDesk } from './desk';
import { getSound } from './sound';

/** Below this, a touch lands on the keyboard and its rings lie flat. */
const KEYBOARD = 65;
const LOCKED = 'Locked by Clearlock', HINT = 'Hold to unlock';
/** How long to hold the fingerprint, how long the chaos builds up, and how long it waits for someone to press Lock it. */
const HOLD = 900, CHAOS = 7000, PATIENCE = 6000;
const NAMES = Object.keys(cast) as Name[];
const $ = <T extends HTMLElement>(id: string) => document.getElementById(id) as T;
/** Runs when something is pressed: as the button goes down with a mouse, and for fingers and keys once it's really a press. */
const onPress = (element: HTMLElement, run: (event: MouseEvent) => void) => {
  let mouse = false;
  element.addEventListener('pointerdown', (event) => {
    mouse = event.pointerType === 'mouse';
    if (mouse && !event.button) run(event);
  });
  element.addEventListener('click', (event) => { if (!mouse || !event.detail) run(event); });
};
/** Lets a promise end early without complaining when nobody is waiting for it. */
const quiet = <T>(promise: Promise<T>) => (promise.catch(() => {}), promise);

export function start() {
  const rig = $('rig'), machine = $('machine'), screen = $('screen'), pill = $<HTMLButtonElement>('pill'), message = $('message');
  const progress = $('progress'), hands = $('hands'), pause = $<HTMLButtonElement>('pause'), relock = $<HTMLButtonElement>('relock');
  const still = matchMedia('(prefers-reduced-motion: reduce)').matches;
  let paused = false, resume: (() => void) | undefined;
  let phase: 'locked' | 'open' | 'locking' = 'locked';
  /** Goes up whenever the laptop is unlocked or locked, so whatever was going on knows it's over. */
  let scene = 0;

  const wait = (ms: number) => quiet(rig.animate([], { duration: ms }).finished);
  const running = () => (paused ? new Promise<void>((done) => (resume = done)) : undefined);
  const desk = startDesk(() => paused || still);
  const sound = getSound();
  const box = (name: Name) => rig.querySelector<HTMLElement>(`[data-who=${name}]`)!;

  // What the pill says: an answer for a moment, else a hint for whoever is about to press it, else that it's locked
  let answer = '', calm = 0, near = false, holding: Animation | undefined;
  const speak = () => (message.textContent = holding ? 'Keep holding' : answer || (near ? HINT : LOCKED));
  const say = (text: string, ms = 2300) => {
    answer = text;
    speak();
    clearTimeout(calm);
    calm = window.setTimeout(() => { answer = ''; speak(); }, ms);
  };

  // The glass holds: rings spread from the touch and the lock shakes its head
  const block = (x: number, y: number) => {
    if (still) return;
    for (const delay of [0, 110]) {
      const ring = document.createElement('div');
      ring.className = 'ring';
      ring.style.left = `${x}%`;
      ring.style.top = `${y}%`;
      rig.append(ring);
      const tilt = y > KEYBOARD ? 'scaleY(.36)' : '';
      const gone = () => ring.remove();
      ring.animate([{ transform: `${tilt} scale(.1)`, opacity: 0.95 }, { transform: `${tilt} scale(1)`, opacity: 0 }], { duration: 620, delay, easing: 'cubic-bezier(.2,.7,.3,1)' }).finished.then(gone, gone);
    }
    pill.animate([0, -7, 6, -4, 2, 0].map((d) => ({ transform: `translate(calc(-50% + ${d}px), -50%)` })), 340);
  };
  const nudge = (percent: number) => machine.animate([{ transform: 'none' }, { transform: `translateY(${percent}%)` }, { transform: `translateY(${-percent * 0.3}%)` }, { transform: 'none' }], { duration: 300, easing: 'ease-out' });

  /** Loads a strip, at half size where that's sharp enough. A strip that's already on its way isn't loaded twice. */
  const loading = new Map<HTMLElement, Promise<void>>();
  const load = (box: HTMLElement) => {
    const start = async () => {
      const sprite = box.querySelector<HTMLElement>('.sprite')!;
      const { src, small, half, frames, width } = box.dataset as Record<string, string>;
      const needed = (rig.clientWidth * Number(width) / 100) * devicePixelRatio;
      const image = new Image();
      image.src = needed <= Number(half) * 1.15 ? small : src;
      await image.decode();
      sprite.style.backgroundSize = `${Number(frames) * 100}% 100%`;
      sprite.style.backgroundImage = `url("${image.src}")`;
    };
    if (!loading.has(box)) loading.set(box, start().catch((error) => { loading.delete(box); throw error; }));
    return quiet(loading.get(box)!);
  };
  const loadVisitor = (name: Name) => quiet(Promise.all([load(box(name)), name === 'friend' && load(hands)]));

  /** Shows a strip's pictures one after another and stays on the last one. */
  const strip = (box: HTMLElement) => {
    const sprite = box.querySelector<HTMLElement>('.sprite')!, last = Number(box.dataset.frames) - 1;
    const x = (frame: number) => `${(Math.min(frame, last) / last) * 100}%`;
    const play = (frames: number[], ms: number, iterations = 1) =>
      sprite.animate({ backgroundPositionX: [...frames, frames[frames.length - 1]].map(x), easing: 'step-end' }, { duration: ms, iterations });
    return {
      show: (frame: number) => (sprite.style.backgroundPositionX = x(frame)),
      play(frames: number[], ms: number) {
        const run = play(frames, ms);
        this.show(frames[frames.length - 1]);
        return quiet(run.finished);
      },
      loop(frames: number[], ms: number) {
        const run = play(frames, ms * frames.length, Infinity);
        this.show(REST);
        return () => run.cancel();
      },
    };
  };

  /** Puts a visitor on stage, out of sight, ready to act. `touch` is called whenever it touches the laptop. */
  const enter = (name: Name, touch: (count: number) => void): Actor => {
    const { hit } = cast[name], who = box(name);
    const body = who.querySelector<HTMLElement>('.body')!, ground = who.querySelector<HTMLElement>('.ground');
    const strips = [strip(who), ...(name === 'friend' ? [strip(hands)] : [])];
    let touches = 0;

    const act: Actor['act'] = (from, to, ms, ease = both) => {
      const steps = Math.max(2, Math.round(ms / 16));
      const frames = Array.from({ length: steps }, (_, i) => Math.round(from + (to - from) * ease((i + 1) / steps)));
      return quiet(Promise.all(strips.map((s) => s.play(frames, ms))));
    };
    const move: Actor['move'] = (frames, ms, easing = 'linear') => {
      const run = body.animate(frames, { duration: ms, easing, fill: 'forwards' });
      body.style.transform = String(frames[frames.length - 1].transform);
      return quiet(run.finished.then(() => run.cancel()));
    };
    const fingers = (frames: Keyframe[], ms: number) => quiet(hands.animate(frames, { duration: ms, easing: 'cubic-bezier(.3,.6,.4,1.2)' }).finished);

    for (const s of strips) s.show(REST);
    body.style.transform = 'translate(0, -999%)';
    who.hidden = false;
    return {
      act, move, wait,
      flip: (frames, ms) => strips[0].play(frames, ms * frames.length),
      loop: (frames, ms) => strips[0].loop(frames, ms),
      walk(frames, ms) {
        const flat = frames.map((k) => ({ ...k, transform: String(k.transform).replace(/, [^)]*\).*/, ', 0)') }));
        ground?.animate(flat, { duration: ms, fill: 'forwards' });
        return move(frames, ms);
      },
      ground: (from, to, ms) => ground?.animate([{ opacity: from, transform: `scale(${0.5 + from / 2})` }, { opacity: to, transform: `scale(${0.5 + to / 2})` }], { duration: ms, easing: 'ease-in', fill: 'forwards' }),
      async react(ms) {
        const last = Number(who.dataset.frames) - 1;
        await strips[0].play([last - 2, last - 1, last], 150);
        await wait(ms);
        await strips[0].play([last - 1, last - 2, REST], 170);
      },
      bump: () => {
        nudge(0.55);
        sound.move('land', hit[0]);
        if (phase === 'locked') block(hit[0] + 15, 91);
      },
      beat: (noise, times, every, gain, rate) => void quiet((async () => {
        for (let i = 0; i < times; i++) {
          await wait(every);
          sound.move(noise, hit[0], gain, rate);
        }
      })()),
      behind: (yes) => (who.style.zIndex = yes ? '1' : ''),
      hands: {
        async grab() { hands.hidden = false; await fingers([{ transform: 'scaleY(0)' }, { transform: 'none' }], 240); },
        async release() { await fingers([{ transform: 'none' }, { transform: 'scaleY(0)' }], 190); hands.hidden = true; },
      },
      async tries(pauses, speed = 1) {
        for (const [i, hold] of pauses.entries()) {
          await act(i ? RAISED + 1 : REST, RAISED, (i ? 40 : 260) * speed, out);
          await wait(hold);
          await act(RAISED, TOUCH, 105 * speed, into);
          touch(touches++);
          await wait(80);
          await act(TOUCH, i === pauses.length - 1 ? REST : RAISED + 1, (i === pauses.length - 1 ? 340 : 170) * speed, both);
        }
      },
    };
  };
  const exit = (name: Name) => {
    const who = box(name);
    who.hidden = true;
    who.style.zIndex = '';
    if (name === 'friend') hands.hidden = true;
    for (const part of who.querySelectorAll('.body, .ground')) part.getAnimations().forEach((a) => a.cancel());
  };

  /** One visitor, on its own, while the laptop is locked. */
  const visit = async (name: Name, mine: number) => {
    const { hit, says, visit } = cast[name];
    await loadVisitor(name);
    if (mine !== scene) return;
    const quip = says[Math.floor(Math.random() * says.length)];
    const actor = enter(name, (count) => {
      block(hit[0] + [0, 2, -2, 1][count % 4], hit[1] + [0, 0.6, -0.4, 0.4][count % 4]);
      if (mine === scene) sound.touch(name, hit[0], !count);
      if (!count) say(quip);
    });
    desk.notice(name);
    try {
      await visit(actor);
    } finally {
      exit(name);
    }
  };

  /** Everyone, one at a time, until the laptop is unlocked. */
  const show = async (first: Name) => {
    const mine = ++scene;
    // While developing, /?who=dog plays only the dog
    const only = import.meta.env.DEV ? (new URLSearchParams(location.search).get('who') as Name | null) : null;
    // Everyone turns up once per round, in a new order each time
    let next: Name[] = [only ?? first], last: Name | undefined;
    const shuffle = () => {
      const names = [...NAMES];
      if (only) return [only];
      for (let i = names.length - 1; i > 0; i--) {
        const j = Math.floor(Math.random() * (i + 1));
        [names[i], names[j]] = [names[j], names[i]];
      }
      if (names[0] === last) names.push(names.shift()!);
      return names;
    };
    try {
      await wait(700);
      while (mine === scene) {
        const name = next.shift()!;
        last = name;
        if (!next.length) next = shuffle();
        loadVisitor(next[0]);
        await running();
        if (mine !== scene) return;
        // Art that didn't load is skipped, not shown broken
        await visit(name, mine).catch(() => mine === scene && wait(1500));
        if (mine !== scene) return;
        // Touch screens can't hover, so the lock says how to open it between visitors
        if (matchMedia('(hover: none)').matches) say(HINT, 1500);
        await wait(500 + Math.random() * 700);
      }
    } catch (error) {
      if (mine === scene) throw error;
    }
  };

  /** Stops everything mid-move and sends whoever is on stage running. */
  const scatter = async (startled: boolean) => {
    const found = NAMES.filter((name) => !box(name).hidden).map((name) => {
      const body = box(name).querySelector<HTMLElement>('.body')!;
      return { name, body, from: getComputedStyle(body).transform, gripping: name === 'friend' && !hands.hidden, behind: box(name).style.zIndex };
    });
    for (const a of rig.getAnimations({ subtree: true })) if (!(a instanceof CSSAnimation || a instanceof CSSTransition)) a.cancel();
    // Let the scenes that were cut short clean up first
    await new Promise((done) => setTimeout(done));
    await Promise.all(found.map(async ({ name, body, from, gripping, behind }, i) => {
      const who = box(name), pictures = strip(who);
      who.hidden = false;
      who.style.zIndex = behind;
      if (gripping) hands.hidden = false;
      body.style.transform = from;
      try {
        // Bounced off the glass
        if (startled) {
          const last = Number(who.dataset.frames) - 1;
          if (name !== 'friend') pictures.show(last);
          const start = from === 'none' ? '' : from;
          await body.animate([{ transform: from, easing: 'cubic-bezier(.1,.8,.3,1)' }, { transform: `${start} ${tall.includes(name) ? 'scale(1.04, .93)' : 'translateY(-9%) scale(1.03, .95)'}`, offset: 0.5, easing: 'ease-in' }, { transform: from }], 320).finished;
          await wait(140 + i * 45);
        }
        if (name === 'parrot') pictures.loop([14, 15, 16, 17, 16, 15], 36);
        const flee = phase === 'open' && name === 'cat' ? [{ transform: 'translate(150%, 60%) rotate(28deg)' }] : phase === 'open' && name === 'dog' ? [{ transform: 'translate(-130%, 0)' }] : mob[name].flee;
        who.querySelector('.ground')?.animate({ opacity: [1, 0] }, { duration: 200, fill: 'forwards' });
        if (gripping) quiet(hands.animate([{ transform: 'none' }, { transform: 'scaleY(0)' }], { duration: 190, delay: 160, fill: 'forwards' }).finished).then((a) => { hands.hidden = true; a.cancel(); });
        await body.animate([{ transform: from, easing: 'cubic-bezier(.4,0,.8,.6)' }, ...flee], { duration: name === 'cat' ? 560 : 430, fill: 'forwards' }).finished;
      } finally {
        exit(name);
        who.getAnimations({ subtree: true }).forEach((a) => a instanceof CSSAnimation || a.cancel());
      }
    }));
  };

  const setOpen = (open: boolean) => {
    screen.classList.toggle('open', open);
    pill.disabled = open;
  };

  const unlock = async () => {
    if (phase !== 'locked') return;
    phase = 'open';
    if (paused) pause.click();
    const mine = ++scene, focused = document.activeElement === pill;
    const ready = Promise.race([Promise.allSettled(NAMES.map(loadVisitor)), new Promise((done) => setTimeout(done, 3000))]);
    near = false;
    holding = undefined;
    answer = '';
    clearTimeout(calm);
    pill.classList.add('welcome');
    message.textContent = 'Welcome back';
    desk.open();
    // On a phone that hasn't made a sound yet, this waits for the finger to lift
    sound.play('latch', { late: 450 });
    if (still) {
      // No motion: straight to the damage, and it stays until someone locks it
      exit('cat');
      setOpen(true);
      for (let i = 0; i < 4; i++) for (const name of NAMES) desk.mess(name);
      for (let i = 0; i < 6; i++) desk.popup();
      await ready;
      rig.classList.add('open');
      for (const name of NAMES) {
        box(name).hidden = false;
        strip(box(name)).show(TOUCH);
        box(name).querySelector<HTMLElement>('.body')!.style.transform = 'none';
      }
      strip(hands).show(TOUCH);
      hands.hidden = false;
      offerLock(focused);
      return;
    }
    try {
      await Promise.all([scatter(false), wait(850)]);
      setOpen(true);
      sound.scene('open');
      rig.classList.add('open');
      // A quiet second, while the last pictures arrive
      await Promise.all([ready, wait(900)]);
      if (mine !== scene) return;
      const began = performance.now();
      const pace = () => Math.max(0.55, 1.05 - ((performance.now() - began) / CHAOS) * 0.5);
      const crowd = (Object.entries(mob) as [Name, (typeof mob)[Name]][]).filter(([name]) => box(name).querySelector<HTMLElement>('.sprite')!.style.backgroundImage);
      const seen = wait(2300);
      for (const [order, [name, { after, peek, rush }]] of crowd.entries()) {
        quiet((async () => {
          await wait(after);
          if (mine !== scene) return;
          const x = name === 'dog' ? 90 : cast[name].hit[0];
          const actor = enter(name, (count) => {
            // Caught halfway by the lock: this touch doesn't count any more, and it's the last one
            if (mine !== scene) throw new Error('locked');
            nudge(0.25);
            desk.mess(name);
            // The two first blows: the video turns into geese, and the agent is stopped
            if (!count && name === 'toddler') sound.play('honk', { x, gain: 0.7, onStage: true });
            else if (!count && name === 'coworker') sound.play('powerDown', { x, gain: 0.6, onStage: true });
            else sound.mess(name, x);
          });
          sound.peek(x, order);
          await peek(actor);
          await seen;
          await wait(after / 3);
          await rush(actor);
          await spree(actor, name, pace);
        })());
      }
      await seen;
      sound.scene('open');
      await wait(CHAOS);
      desk.stopAgent();
      sound.play('pile', { onStage: true });
      for (let i = 0; i < 9; i++) {
        desk.popup();
        nudge(0.4);
        await wait(80);
      }
      offerLock(focused);
      await wait(PATIENCE);
      lock(false);
    } catch (error) {
      if (mine === scene) throw error;
    }
  };

  const offerLock = (focus: boolean) => {
    relock.hidden = false;
    if (!still) {
      sound.scene('offer');
      sound.play('offer');
    }
    if (focus) relock.focus();
  };

  const lock = async (pressed: boolean) => {
    if (phase !== 'open') return;
    phase = 'locking';
    if (paused) pause.click();
    // One clunk, and then nothing: the quiet is the point
    sound.cut();
    sound.scene('quiet');
    sound.play('clunk', { gain: pressed ? 1.3 : 0.65 });
    if (pressed) sound.engage();
    scene++;
    const focused = document.activeElement === relock;
    relock.hidden = true;
    setOpen(false);
    pill.classList.remove('welcome');
    speak();
    if (still) {
      NAMES.forEach(exit);
      while (desk.undo());
    } else {
      const running = scatter(true);
      // scatter stops every animation on the stage first, so the glass comes down after it
      await new Promise((done) => setTimeout(done));
      pill.animate([{ transform: 'translate(-50%, -50%) scale(.4)', opacity: 0 }, { transform: 'translate(-50%, -50%) scale(1.12)', opacity: 1, offset: 0.6 }, { transform: 'translate(-50%, -50%)' }], { duration: 320, easing: 'ease-out' });
      for (const [x, y] of [[24, 22], [50, 34], [78, 20], [30, 52], [72, 50]]) block(x, y);
      await running;
      await wait(250);
      // The app can't undo what they did, so this is plainly a tape being rewound
      clearTimeout(calm);
      message.textContent = screen.clientWidth < 260 ? 'Again, locked' : 'Let’s try that again, locked';
      screen.classList.add('rewind');
      const step = Math.max(16, 1500 / Math.max(1, desk.damage()));
      const tape = sound.play('tape', { rate: 0.7, gain: 0.22, loop: true, onStage: true });
      tape.speed(1.6, (step * desk.damage()) / 1000);
      while (desk.undo()) await wait(step);
      await wait(350);
      screen.classList.remove('rewind');
      tape.stop(25);
      sound.play('press', { gain: 0.55, rate: 0.85, onStage: true });
    }
    rig.classList.remove('open');
    desk.close();
    phase = 'locked';
    // The lock stopped the hands, not the work, and that has to be heard too
    sound.scene('locked');
    sound.play('carryOn', { delay: still ? 350 : 160, gain: 0.65 });
    speak();
    if (focused) pill.focus();
    if (still) caughtInTheAct();
    else {
      await wait(900);
      if (phase === 'locked') show(NAMES[Math.floor(Math.random() * NAMES.length)]);
    }
  };
  relock.addEventListener('click', () => lock(true));
  relock.addEventListener('pointerdown', () => sound.play('press'));

  // Holding the fingerprint, with a pointer, a finger or the keyboard
  let pins: ReturnType<typeof sound.play>[] = [];
  const press = () => {
    if (phase !== 'locked' || holding) return;
    NAMES.forEach(loadVisitor);
    const fill = progress.animate({ strokeDashoffset: [1, 0], opacity: [1, 1] }, { duration: HOLD, fill: 'forwards' });
    holding = fill;
    speak();
    sound.engage();
    // Nobody else is heard while the visitor holds on
    sound.hush(true);
    // The pins of the lock lift one by one while the ring fills
    pins = Array.from({ length: 6 }, (_, i) => sound.play('pin', { delay: (i * HOLD) / 6, rate: 1.07 ** i, gain: 0.7 + i * 0.08 }));
    quiet(fill.finished).then(() => { fill.cancel(); unlock(); }, () => {});
  };
  const release = () => {
    if (!holding || phase !== 'locked') return;
    holding.cancel();
    holding = undefined;
    pins.forEach((pin) => pin.stop());
    sound.hush(paused);
    sound.play('slip');
    // A quick click only gets the hint
    say(HINT, 1600);
  };
  pill.addEventListener('pointerdown', (event) => {
    if (event.button) return;
    pill.setPointerCapture(event.pointerId);
    press();
  });
  for (const type of ['pointerup', 'pointercancel', 'blur']) pill.addEventListener(type, release);
  pill.addEventListener('contextmenu', (event) => event.preventDefault());
  const isPress = (event: KeyboardEvent) => event.key === ' ' || event.key === 'Enter';
  pill.addEventListener('keydown', (event) => {
    if (!isPress(event)) return;
    event.preventDefault();
    if (!event.repeat) press();
  });
  pill.addEventListener('keyup', (event) => {
    if (!isPress(event)) return;
    event.preventDefault();
    release();
  });
  // Screen readers click without holding
  pill.addEventListener('click', (event) => { if (!event.detail) unlock(); });
  for (const type of ['pointerenter', 'focus']) pill.addEventListener(type, (event) => {
    if (event instanceof PointerEvent && event.pointerType === 'touch') return;
    near = phase === 'locked';
    if (!near) return;
    answer = '';
    speak();
  });
  for (const type of ['pointerleave', 'blur']) pill.addEventListener(type, () => {
    near = false;
    if (phase === 'locked') speak();
  });

  const replies = ['Not you either', 'Nice try', 'Hands off, visitor'];
  let tries = 0;
  onPress(screen, (event) => {
    if (pill.contains(event.target as Node)) return;
    const view = screen.getBoundingClientRect();
    const x = ((event.clientX - view.left) / view.width) * 100, y = ((event.clientY - view.top) / view.height) * 100;
    if (phase === 'open') {
      // Unlocked, the visitor's clicks make a mess too
      desk.popup(x, y);
      sound.click(x);
      if (!still) nudge(0.25);
    } else if (phase === 'locked') {
      const area = rig.getBoundingClientRect();
      sound.engage();
      sound.knock(x, Math.min(1, Math.hypot(x - 50, y - 50) / 70));
      block(((event.clientX - area.left) / area.width) * 100, ((event.clientY - area.top) / area.height) * 100);
      say(replies[tries++ % replies.length]);
    }
  });

  pause.addEventListener('click', (event) => {
    paused = !paused;
    // Locking and unlocking press this button too, and that's not for anyone's ears
    if (event.isTrusted) sound.play('tick', { rate: paused ? 0.8 : 1.2 });
    sound.hush(paused);
    pause.setAttribute('aria-pressed', String(paused));
    pause.setAttribute('aria-label', paused ? 'Play the animation' : 'Pause the animation');
    for (const animation of document.getAnimations()) {
      if (animation instanceof CSSTransition) continue;
      if (paused && animation.playState === 'running') animation.pause();
      else if (!paused && animation.playState === 'paused') animation.play();
    }
    if (!paused) resume?.();
  });

  sound.button($('sound'));
  for (const link of document.querySelectorAll('a')) onPress(link, () => sound.play(link.classList.contains('button') ? 'press' : 'tick'));

  /** No motion: one interruption, caught in the act. */
  const caughtInTheAct = () => loadVisitor('cat').then(() => {
    if (phase !== 'locked') return;
    box('cat').hidden = false;
    box('cat').querySelector<HTMLElement>('.body')!.style.transform = 'none';
    strip(box('cat')).show(TOUCH);
    answer = cast.cat.says[0];
    speak();
  });

  if (still) caughtInTheAct();
  else show('cat');
}
