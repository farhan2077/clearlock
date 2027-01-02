// The six visitors: how each one turns up, tries its luck and leaves, and how they all behave once the laptop is unlocked.
import type { Name } from './desk';
import type { Sound } from './synth';

/** The order of the pictures in every character's strip (see site/art/render.swift). */
export const REST = 0, RAISED = 6, TOUCH = 12;
const BLINK = 13, LEFT = 14, RIGHT = 15;
const FLAP = [14, 15, 16, 17, 16, 15];

interface Visitor {
  /** Where each touch lands on the laptop, in percent of its picture. */
  hit: [x: number, y: number];
  /** What the lock says back. */
  says: string[];
  /** The whole visit, from turning up to leaving. */
  visit: (stage: Actor) => Promise<unknown>;
}

export interface Actor {
  /** Moves the whole character and leaves it where the last keyframe is. */
  move: (frames: Keyframe[], ms: number, easing?: string) => Promise<unknown>;
  /** Runs through the pictures from one to another. */
  act: (from: number, to: number, ms: number, ease?: Ease) => Promise<unknown>;
  /** Shows pictures one by one, each for the same time. */
  flip: (frames: number[], ms: number) => Promise<unknown>;
  /** Repeats pictures until told to stop. */
  loop: (frames: number[], ms: number) => () => void;
  ground: (from: number, to: number, ms: number) => void;
  /** Moves along the ground, taking the shadow with it. */
  walk: (frames: Keyframe[], ms: number) => Promise<unknown>;
  hands: { grab: () => Promise<unknown>; release: () => Promise<unknown> };
  /** Wind up and touch, once for every pause given (how long to hold the wind-up). */
  tries: (pauses: number[], speed?: number) => Promise<unknown>;
  /** Reacts to being blocked, and gets over it. */
  react: (ms: number) => Promise<unknown>;
  bump: () => void;
  /** Makes the same sound at a steady pace, like footsteps or wing beats. */
  beat: (sound: Sound, times: number, every: number, gain?: number, rate?: number) => void;
  /** Goes behind the laptop, or back to its usual place. */
  behind: (yes: boolean) => void;
  wait: (ms: number) => Promise<unknown>;
}

export type Ease = (t: number) => number;
export const out: Ease = (t) => 1 - (1 - t) ** 3;
export const into: Ease = (t) => t ** 2.4;
export const both: Ease = (t) => t * t * (3 - 2 * t);

const at = (x: number, y: number, more = '') => ({ transform: `translate(${x}%, ${y}%) ${more}` });
const SQUASH = 'cubic-bezier(.3,0,.4,1)';

/** Steps along the ground, with a small hop in each. */
const trot = (from: number, to: number, steps: number, hop: number, lean: number): Keyframe[] => {
  const frames: Keyframe[] = [];
  for (let i = 0; i <= steps * 2; i++) {
    const x = from + (to - from) * out(i / (steps * 2)), air = i % 2;
    frames.push({ ...at(x, air ? -hop : 0, `rotate(${air ? lean : 0}deg) scaleY(${air ? 1.015 : 0.975})`), easing: air ? 'cubic-bezier(.5,0,.8,.6)' : 'cubic-bezier(.2,.4,.5,1)' });
  }
  frames[frames.length - 1] = { transform: 'none' };
  return frames;
};

/** The same steps backwards, away from the laptop. */
const leave = (to: number, steps: number, hop: number, lean: number) =>
  trot(to, 0, steps, hop, lean).reverse().map((k) => ({ ...k, easing: 'cubic-bezier(.4,.2,.6,.9)' }));

export const cast: Record<Name, Visitor> = {
  cat: {
    hit: [63, 90], says: ['Not today, kitty', 'Still no, kitty'],
    async visit(c) {
      c.ground(0, 1, 420);
      c.flip([3], 460);
      await c.move([{ ...at(6, -300, 'rotate(-5deg) scale(.96,1.05)'), easing: 'cubic-bezier(.5,0,.95,.7)' }, { transform: 'scale(.98,1.04)' }], 460);
      c.bump();
      c.act(3, REST, 200);
      await c.move([{ transform: 'scale(.98,1.04)', easing: SQUASH }, { transform: 'scale(1.1,.86)', offset: 0.3, easing: SQUASH }, { transform: 'scale(.97,1.035)', offset: 0.62, easing: SQUASH }, { transform: 'none' }], 460);
      await c.wait(260);
      await c.flip([BLINK, REST], 120);
      await c.flip([LEFT, REST, RIGHT, REST], 130);
      await c.tries([340]);
      await c.react(620);
      await c.tries([260, 40]);
      await c.wait(300);
      await c.flip([BLINK, REST], 150);
      await c.flip([RIGHT, REST, LEFT, REST], 150);
      await c.wait(380);
      c.ground(1, 0, 320);
      await c.move([{ transform: 'none', easing: SQUASH }, { transform: 'scale(1.06,.9)', offset: 0.24, easing: 'cubic-bezier(.2,.5,.5,1)' }, { ...at(46, -34, 'rotate(8deg) scale(.96,1.05)'), offset: 0.56, easing: 'cubic-bezier(.5,0,.8,.6)' }, at(150, 130, 'rotate(28deg)')], 860);
    },
  },
  dog: {
    hit: [30.7, 89], says: ['Paws off, buddy', 'Good dog. Still no'],
    async visit(c) {
      const wag = c.loop([REST, LEFT, REST, RIGHT], 80);
      c.beat('paw', 4, 262, 0.55, 0.95);
      await c.walk(trot(-120, 0, 4, 5, -2), 1050);
      await c.wait(420);
      wag();
      await c.tries([240, 90]);
      await c.wait(160);
      await c.react(760);
      await c.tries([180]);
      const again = c.loop([REST, LEFT, REST, RIGHT], 75);
      await c.wait(900);
      again();
      await c.flip([BLINK, REST], 140);
      await c.wait(200);
      await c.walk(leave(-120, 4, 5, -2), 980);
    },
  },
  toddler: {
    hit: [45, 86], says: ['Nope, little one', 'Smash all you like'],
    async visit(c) {
      await c.move([{ ...at(-8, 105, 'rotate(-7deg)'), easing: 'cubic-bezier(.2,.7,.3,1)' }, { ...at(0, -4, 'rotate(1.5deg)'), offset: 0.7, easing: SQUASH }, { transform: 'none' }], 720);
      await c.wait(260);
      await c.flip([BLINK, REST], 110);
      await c.tries([160, 10], 0.8);
      await c.wait(420);
      await c.tries([420], 0.9);
      await c.wait(180);
      await c.react(820);
      await c.wait(160);
      await c.move([{ transform: 'none', easing: SQUASH }, { ...at(0, -3), offset: 0.25, easing: 'cubic-bezier(.5,0,.8,.5)' }, at(-6, 105, 'rotate(-6deg)')], 620);
    },
  },
  friend: {
    hit: [59.5, 9], says: ['Nothing to see here', 'You can look, though'],
    async visit(c) {
      await c.hands.grab();
      await c.wait(160);
      await c.move([{ ...at(0, 80), easing: 'cubic-bezier(.3,.7,.3,1)' }, at(0, 24)], 520);
      await c.flip([LEFT, LEFT, LEFT, REST, RIGHT, RIGHT, RIGHT, REST, BLINK, REST], 140);
      await c.move([{ ...at(0, 24), easing: 'cubic-bezier(.3,.6,.3,1)' }, { ...at(0, -3), offset: 0.75, easing: SQUASH }, at(0, 6)], 560);
      await c.wait(160);
      await c.tries([220, 60, 60], 1.15);
      await c.wait(260);
      await c.flip([BLINK, REST, LEFT, LEFT, REST], 150);
      await c.wait(200);
      const down = c.move([{ ...at(0, 6), easing: SQUASH }, { ...at(0, 1), offset: 0.3, easing: 'cubic-bezier(.6,0,.9,.5)' }, at(0, 80)], 520);
      await c.wait(260);
      await Promise.all([down, c.hands.release()]);
    },
  },
  coworker: {
    hit: [46, 51], says: ['Not even for a sec', 'Ask the owner first'],
    async visit(c) {
      c.beat('step', 3, 350, 0.7);
      await c.move(trot(75, 0, 3, 1.6, 0.8), 1050);
      await c.wait(300);
      await c.flip([BLINK, REST], 120);
      await c.tries([260, 90], 1.05);
      await c.wait(260);
      await c.tries([200], 1.2);
      await c.wait(140);
      await c.react(820);
      await c.wait(120);
      await c.move(leave(75, 3, 1.6, 0.8), 940);
    },
  },
  parrot: {
    hit: [78.5, 3.5], says: ['No pecking', 'Polly wants a login'],
    async visit(c) {
      c.beat('flap', 5, 252, 0.8);
      let land = c.loop(FLAP, 42);
      await c.move([{ ...at(-215, -150, 'rotate(10deg)'), easing: 'cubic-bezier(.3,.3,.6,.9)' }, { ...at(-60, -42, 'rotate(5deg)'), offset: 0.6, easing: 'cubic-bezier(.3,.3,.5,1)' }, { ...at(-4, -16, 'rotate(-5deg)'), offset: 0.85, easing: 'ease-in' }, { transform: 'none' }], 1250);
      land();
      await c.move([{ transform: 'scale(1.05,.92)', easing: SQUASH }, { transform: 'scale(.98,1.03)', offset: 0.5, easing: SQUASH }, { transform: 'none' }], 300);
      await c.wait(260);
      await c.flip([BLINK, REST], 110);
      await c.tries([180, 20, 20], 0.8);
      await c.wait(120);
      await c.react(640);
      await c.tries([120], 0.8);
      await c.flip([BLINK, REST], 110);
      await c.wait(260);
      await c.move([{ transform: 'none', easing: SQUASH }, { transform: 'scale(1.04,.92)' }], 150);
      c.beat('flap', 4, 228, 0.8);
      land = c.loop(FLAP, 38);
      await c.move([{ transform: 'scale(1.04,.92)', easing: 'cubic-bezier(.3,.5,.6,1)' }, { ...at(16, -34, 'rotate(6deg)'), offset: 0.35, easing: 'cubic-bezier(.5,.2,.8,.7)' }, at(190, -185, 'rotate(14deg)')], 1050);
      land();
    },
  },
};

/** While it's unlocked, they all come at once: first a look, then in they go. Their places are in Stage.astro (.rig.open). */
interface Looter {
  /** Milliseconds after the first one. */
  after: number;
  peek: (c: Actor) => Promise<unknown>;
  rush: (c: Actor) => Promise<unknown>;
  /** Where it runs or flies when the laptop locks again. */
  flee: Keyframe[];
}
const pop = (from: string, to: string): Keyframe[] => [{ transform: from, easing: 'cubic-bezier(.2,.8,.3,1.25)' }, { transform: to }];
const land: Keyframe[] = [{ transform: 'scale(1.08,.88)', easing: SQUASH }, { transform: 'scale(.98,1.03)', offset: 0.55, easing: SQUASH }, { transform: 'none' }];

export const mob: Record<Name, Looter> = {
  friend: {
    after: 0,
    async peek(c) {
      await c.hands.grab();
      await c.move(pop('translate(0, 80%)', 'translate(0, 24%)'), 320);
      await c.flip([LEFT, LEFT, RIGHT, RIGHT, REST], 150);
    },
    rush: (c) => c.move(pop('translate(0, 24%)', 'translate(0, 6%)'), 260),
    flee: [{ transform: 'translate(0, 80%)' }],
  },
  toddler: {
    after: 220,
    async peek(c) {
      await c.move(pop('translate(-10%, 105%)', 'translate(-6%, 58%)'), 340);
      await c.flip([BLINK, REST], 120);
    },
    rush: (c) => c.move(pop('translate(-6%, 58%)', 'none'), 320),
    flee: [{ transform: 'translate(-6%, 108%) rotate(-6deg)' }],
  },
  coworker: {
    after: 430,
    async peek(c) {
      await c.move(pop('translate(70%, 0) rotate(6deg)', 'translate(30%, 0) rotate(-3deg)'), 360);
      await c.flip([BLINK, REST], 120);
    },
    rush: (c) => c.move([{ transform: 'translate(30%, 0) rotate(-3deg)', easing: 'ease-out' }, { transform: 'none' }], 340),
    flee: [{ transform: 'translate(80%, 0) rotate(4deg)' }],
  },
  cat: {
    after: 620,
    async peek(c) {
      c.behind(true);
      await c.move(pop('translate(0, -120%)', 'translate(0, -172%)'), 340);
      await c.flip([BLINK, REST], 120);
    },
    // Up and over the lid, onto the keys
    async rush(c) {
      await c.move([{ transform: 'translate(0, -172%)', easing: 'cubic-bezier(.2,.6,.5,1)' }, { transform: 'translate(0, -205%) scale(.96, 1.06)' }], 200);
      c.behind(false);
      c.ground(0, 1, 260);
      await c.move([{ transform: 'translate(0, -205%) scale(.96, 1.06)', easing: 'cubic-bezier(.5,0,.9,.6)' }, { transform: 'scale(.98, 1.04)' }], 300);
      c.bump();
      await c.move(land, 300);
    },
    flee: [{ transform: 'translate(0, 0) scale(1.06, .88)', offset: 0.2, easing: 'cubic-bezier(.3,.4,.7,1)' }, { transform: 'translate(-30%, -330%) rotate(-24deg)' }],
  },
  dog: {
    after: 780,
    async peek(c) {
      await c.walk([{ transform: 'translate(-110%, 0)', easing: 'cubic-bezier(.2,.8,.3,1.2)' }, { transform: 'translate(-52%, 0)' }], 340);
      await c.flip([LEFT, REST, RIGHT, REST], 70);
    },
    rush: (c) => c.walk(trot(-52, 0, 2, 7, -3), 420),
    flee: [{ transform: 'translate(-60%, -8%) rotate(-4deg)', offset: 0.5 }, { transform: 'translate(-135%, 0)' }],
  },
  parrot: {
    after: 940,
    async peek(c) {
      c.behind(true);
      await c.move(pop('translate(0, 75%)', 'translate(0, 34%)'), 300);
      await c.flip([BLINK, REST], 110);
    },
    async rush(c) {
      c.beat('flap', 2, 228, 0.7);
      const stop = c.loop(FLAP, 38);
      await c.move([{ transform: 'translate(0, 34%)', easing: 'ease-out' }, { transform: 'translate(8%, -30%)' }], 240);
      c.behind(false);
      await c.move([{ transform: 'translate(8%, -30%)', easing: 'ease-in' }, { transform: 'none' }], 240);
      stop();
      await c.move(land, 220);
    },
    flee: [{ transform: 'translate(190%, -185%) rotate(14deg)' }],
  },
};

/** They stand below the page's edge, so lifting them would show where they end. */
export const tall: Name[] = ['toddler', 'coworker'];

/** Grabs at everything, over and over, faster as `pace` drops, until the laptop locks. */
export async function spree(c: Actor, name: Name, pace: () => number) {
  const some = (most: number) => Math.random() * most * pace();
  for (;;) {
    const twice = name === 'toddler' || name === 'parrot' || Math.random() < 0.3;
    await c.tries(twice ? [some(110), some(40)] : [some(170)], pace());
    // These two are cut off by the page's edge, so they stretch where the others hop
    const hop = tall.includes(name) ? 'scale(.98, 1.03)' : 'translate(0, -7%) scale(.98, 1.03)';
    if (Math.random() < 0.4) await c.move([{ transform: 'none', easing: 'ease-out' }, { transform: hop, offset: 0.45, easing: 'ease-in' }, { transform: 'none' }], 260 * pace());
    await c.wait(40 + some(260));
  }
}
