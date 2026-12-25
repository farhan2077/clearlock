// Plays the interruptions one after another, in random order, forever.
// Every wait is itself an animation, so pausing the page's animations pauses the whole show.

type Move = [from: string, to: string];
interface Visitor {
  enter: Move;
  leave: string;
  /** Where each hit lands on the laptop, in percent of its picture. */
  hit: [x: number, y: number];
  hits: number;
  /** What the lock says back. */
  says: string[];
  landing?: boolean;
}

const cast: Record<string, Visitor> = {
  cat: { enter: ['translateY(-260%)', 'none'], leave: 'translate(140%, -60%) rotate(24deg)', hit: [83, 86], hits: 2, says: ['Not today, kitty', 'Still no, kitty'], landing: true },
  dog: { enter: ['translateX(-150%)', 'none'], leave: 'translateX(-150%)', hit: [26, 86], hits: 3, says: ['Paws off, buddy', 'Good dog. Still no'] },
  toddler: { enter: ['translate(-40%, 105%) rotate(-10deg)', 'none'], leave: 'translate(-40%, 105%) rotate(-10deg)', hit: [43, 77], hits: 4, says: ['Nope, little one', 'Smash all you like'] },
  friend: { enter: ['translateY(75%)', 'none'], leave: 'translateY(75%)', hit: [50, 7], hits: 2, says: ['Nothing to see here', 'You can look, though'] },
  coworker: { enter: ['translateX(90%)', 'none'], leave: 'translateX(90%)', hit: [48, 80], hits: 3, says: ['Not even for a sec', 'Ask the owner first'] },
  parrot: { enter: ['translate(260%, -190%) rotate(20deg)', 'none'], leave: 'translate(-320%, -190%) rotate(-16deg)', hit: [72, 7], hits: 4, says: ['No pecking', 'Polly wants a login'] },
};

/** Below this, a touch lands on the keyboard and its rings lie flat. */
const KEYBOARD = 65;
const LOCKED = 'Locked by Clearlock';
const $ = <T extends HTMLElement>(id: string) => document.getElementById(id) as T;

export function start() {
  const rig = $('rig'), screen = $('screen'), pill = $('pill'), message = $('message');
  const hands = $('hands'), photos = $('photos'), pause = $<HTMLButtonElement>('pause');
  const still = matchMedia('(prefers-reduced-motion: reduce)').matches;
  let paused = false, resume: (() => void) | undefined;

  const wait = (ms: number) => rig.animate([], { duration: ms }).finished;
  const running = () => (paused ? new Promise<void>((done) => (resume = done)) : undefined);

  let calm = 0;
  const say = (text: string) => {
    message.textContent = text;
    clearTimeout(calm);
    calm = window.setTimeout(() => (message.textContent = LOCKED), 2300);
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
      ring.animate([{ transform: `${tilt} scale(.1)`, opacity: 0.95 }, { transform: `${tilt} scale(1)`, opacity: 0 }], { duration: 620, delay, easing: 'cubic-bezier(.2,.7,.3,1)' }).finished.then(() => ring.remove());
    }
    pill.animate([0, -7, 6, -4, 2, 0].map((d) => ({ transform: `translate(calc(-50% + ${d}px), -50%)` })), 340);
  };

  const load = async (name: string) => {
    const who = rig.querySelector<HTMLElement>(`[data-who=${name}]`)!;
    const sprite = who.firstElementChild as HTMLElement;
    if (!sprite.style.backgroundImage) {
      const image = new Image();
      image.src = who.dataset.src!;
      await image.decode();
      sprite.style.backgroundImage = `url("${image.src}")`;
    }
    return { who, sprite };
  };

  const visit = async (name: string) => {
    const { enter, leave, hit, hits, says, landing } = cast[name];
    const { who, sprite } = await load(name);
    const frames = (forward: boolean, ms: number) =>
      sprite.animate({ backgroundPositionX: forward ? ['0%', '100%'] : ['100%', '0%'] }, { duration: ms, easing: 'steps(6, jump-none)', fill: 'forwards' }).finished;

    who.hidden = false;
    if (landing) {
      await who.animate([{ transform: enter[0], easing: 'cubic-bezier(.5,0,.9,.6)' }, { transform: 'none', offset: 0.62 }, { transform: 'scale(1.09,.88)', offset: 0.74 }, { transform: 'scale(.97,1.04)', offset: 0.88 }, { transform: 'none' }], { duration: 820 }).finished;
      block(hit[0], hit[1]);
    } else {
      await who.animate({ transform: enter }, { duration: 620, easing: 'cubic-bezier(.2,.9,.3,1.12)' }).finished;
    }
    if (name === 'friend') {
      hands.hidden = false;
      hands.animate({ transform: ['translateY(-9%)', 'none'], opacity: [0, 1] }, { duration: 170, easing: 'ease-out' });
    }
    await wait(420);
    const quip = says[Math.floor(Math.random() * says.length)];
    for (let i = 0; i < hits; i++) {
      await frames(true, name === 'friend' ? 420 : 170);
      block(hit[0] + (i % 2 ? 3 : -2), hit[1]);
      if (i === 0) say(quip);
      await frames(false, name === 'friend' ? 520 : 230);
      await wait(i === hits - 1 ? 900 : 90);
    }
    if (name === 'friend') {
      await hands.animate({ transform: ['none', 'translateY(-9%)'], opacity: [1, 0] }, { duration: 140 }).finished;
      hands.hidden = true;
    }
    await who.animate({ transform: ['none', leave] }, { duration: 560, easing: 'cubic-bezier(.6,0,.9,.5)' }).finished;
    who.hidden = true;
  };

  const show = async () => {
    // The cat goes first; after that, everyone turns up once per round in a new order
    let next = ['cat'], last = '';
    const shuffle = () => {
      const names = Object.keys(cast);
      for (let i = names.length - 1; i > 0; i--) {
        const j = Math.floor(Math.random() * (i + 1));
        [names[i], names[j]] = [names[j], names[i]];
      }
      if (names[0] === last) names.push(names.shift()!);
      return names;
    };
    await wait(700);
    for (;;) {
      const name = next.shift()!;
      last = name;
      if (!next.length) next = shuffle();
      load(next[0]).catch(() => {});
      await running();
      // Art that didn't load is skipped, not shown broken
      await visit(name).catch(() => wait(1500));
      await wait(500 + Math.random() * 700);
    }
  };

  let count = 1204;
  setInterval(() => {
    if (paused || still) return;
    count = count >= 1860 ? 1 : count + 1 + Math.floor(Math.random() * 3);
    photos.textContent = `${Math.min(count, 1860).toLocaleString('en-US')} of 1,860`;
  }, 700);

  const replies = ['Not you either', 'Nice try', 'Hands off, visitor'];
  let tries = 0;
  screen.addEventListener('click', (event) => {
    const box = rig.getBoundingClientRect();
    block(((event.clientX - box.left) / box.width) * 100, ((event.clientY - box.top) / box.height) * 100);
    say(replies[tries++ % replies.length]);
  });

  pause.addEventListener('click', () => {
    paused = !paused;
    pause.setAttribute('aria-pressed', String(paused));
    pause.setAttribute('aria-label', paused ? 'Play the animation' : 'Pause the animation');
    for (const animation of document.getAnimations()) {
      if (animation instanceof CSSTransition) continue;
      if (paused && animation.playState === 'running') animation.pause();
      else if (!paused && animation.playState === 'paused') animation.play();
    }
    if (!paused) resume?.();
  });

  if (still) {
    // No motion: one interruption, caught in the act
    load('cat').then(({ who, sprite }) => {
      who.hidden = false;
      sprite.style.backgroundPositionX = '100%';
      message.textContent = cast.cat.says[0];
    });
  } else {
    show();
  }
}
