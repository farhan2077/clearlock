// Keeps the laptop's screen busy: the video plays, the coding agent works and Slack chats on. While it's locked, nothing
// here ever stops. Unlocked, everyone's touches make a mess of it, and every bit of mess knows how to undo itself.
export type Name = 'cat' | 'dog' | 'toddler' | 'friend' | 'coworker' | 'parrot';

/** What the people on Slack make of each visitor. */
const noticed: Record<Name, [who: string, text: string]> = {
  cat: ['Sam', 'is there a cat on your laptop?'],
  dog: ['Maya', 'I can hear a dog'],
  toddler: ['Sam', 'who is yelling?'],
  friend: ['Maya', 'someone’s reading over your shoulder'],
  coworker: ['Sam', 'Greg is at your desk again'],
  parrot: ['Maya', 'was that a PARROT'],
};
const chat: [who: string, text: string][] = [
  ['Agent', 'Dark mode: 9 of 12 screens done'],
  ['Maya', 'no rush, it’s doing great without you'],
  ['Agent', 'All tests passing. Starting the next one'],
  ['Sam', 'how is it still working?'],
];
/** kind: the line's look. do: a step, ok: good news, add and cut: a changed line, sub: a detail. */
const work: [kind: string, text: string][] = [
  ['do', 'Read src/screens/Profile.tsx'], ['sub', '214 lines'],
  ['do', 'Edit src/screens/Profile.tsx'], ['cut', '- background: "#fff"'], ['add', '+ background: theme.paper'], ['add', '+ color: theme.ink'],
  ['do', 'Run npm test'], ['ok', '✓ 48 passed'],
  ['do', 'Read src/screens/Photos.tsx'], ['sub', '167 lines'],
  ['do', 'Edit src/screens/Photos.tsx'], ['cut', '- border: "1px solid #ddd"'], ['add', '+ border: theme.line'],
  ['do', 'Run npm run build'], ['ok', '✓ built in 1.8s'],
];

/** What each of them does to an unlocked laptop, one step per touch. */
const typed = ['jjjjjkkkkk;;;;', 'ggggggggggggggg', 'asdfghjkl;;;;', ']]]]]]p0000000', 'mmmmmmmmmmmm', 'hhhhhjjjjj,,,,'];
const confessed = ['I quit', 'also I ate Sam’s lunch', 'love you all. even Greg', 'who wants my chair'];
const answers: [who: string, text: string][] = [['Maya', 'WAIT WHAT'], ['Sam', 'that was YOU?'], ['Maya', 'are you ok'], ['Sam', 'someone lock that laptop']];
const shows: [title: string, by: string, hue: number, pace: number][] = [
  ['Learn the tuba in one hour', 'Brass Class', 140, 3],
  ['Honk compilation (LOUD)', 'Goose Facts', 250, 5],
  ['10 hours of car alarms', 'Slow TV', 70, 7],
  ['My first drum kit', 'Tiny Drummer', 310, 9],
];
const orders: [kind: string, text: string][] = [
  ['cut', '^C stopped by Greg'], ['ask', 'just checking something'], ['ask', 'undo everything'], ['cut', '✗ 48 failed'], ['ask', 'make it pop more'], ['cut', '✗ 96 failed'], ['ask', 'never mind'],
];
/** Where the windows get dragged, in percent of their own size. */
const drags: [win: string, to: string][] = [
  ['code', 'translate(-34%, 26%) rotate(-7deg)'], ['slack', 'translate(-30%, -42%) rotate(5deg)'], ['video', 'translate(9%, 12%) rotate(-4deg)'],
  ['code', 'translate(-62%, 88%) rotate(9deg)'], ['slack', 'translate(6%, -58%) rotate(-8deg)'], ['video', 'translate(20%, 40%) rotate(8deg) scale(.4)'],
];
const popups: [title: string, text: string, button: string][] = [
  ['You won a cracker!', 'Peck here to claim it', 'Claim'],
  ['Print 400 copies?', 'This can’t be undone', 'Print'],
  ['Update now?', 'It’ll only take 3 hours', 'Sure'],
  ['Are you sure?', 'Really, really sure?', 'Yes'],
  ['Empty the trash?', 'It has your thesis in it', 'Empty'],
  ['Reply to all?', '1,204 people', 'Send'],
  ['Allow parrot?', 'It wants to use the camera', 'Allow'],
  ['Order placed', '40 kg of birdseed', 'Great'],
];
const clicks: [title: string, text: string, button: string][] = [
  ['Was that you?', 'You’re not helping', 'Sorry'], ['Nice click', 'It opened another one', 'Oops'], ['Stop clicking', 'It makes more of these', 'No'], ['Have you tried', 'locking it?', 'Hm'],
];
const clock = (s: number) => `${Math.floor(s / 60)}:${String(s % 60).padStart(2, '0')}`;

export function startDesk(stopped: () => boolean) {
  const get = (id: string) => document.getElementById(id)!;
  const log = get('log'), thread = get('thread'), typing = get('typing'), played = get('played'), spent = get('spent'), bar = get('bar');
  const title = get('title'), by = get('by'), player = get('player'), volume = get('volume'), working = get('working'), state = get('state'), piles = get('popups');
  const LENGTH = 758;
  let video = 252, busy = 372, step = 0, line = 0, queue: [string, string][] = [], quiet = 0, writing = 0;
  let open = false, agent = true, before = { video, busy }, undos: (() => void)[] = [], reply = 0, opened = 0;
  const done: Record<string, number> = {};

  /** Adds an element at the end and drops the ones that scrolled out of view. */
  const add = (list: HTMLElement, item: HTMLElement, keep: number) => {
    list.append(item);
    while (list.children.length > keep) list.firstElementChild!.remove();
  };
  const post = ([who, text]: [string, string]) => {
    const item = get('people').querySelector<HTMLElement>(`[data-from="${who}"]`)!.cloneNode(true) as HTMLElement;
    item.querySelector('p')!.textContent = text;
    // Unlocked, nothing is dropped, so everything can be rewound
    add(thread, item, open ? 99 : 9);
    if (open) undos.push(() => item.remove());
  };
  const print = ([kind, text]: [string, string]) => {
    const row = document.createElement('div');
    row.className = kind;
    row.textContent = text;
    add(log, row, open ? 99 : 16);
    if (open) undos.push(() => row.remove());
  };
  /** Changes something for as long as the laptop is unlocked. */
  const change = <T>(value: T, now: T, set: (value: T) => void) => {
    set(now);
    undos.push(() => set(value));
  };
  const speed = (rate: number) => player.querySelectorAll('.roll').forEach((roll) => roll.getAnimations().forEach((a) => (a.playbackRate = rate)));
  const show = (text: string, name: string, hue: number, pace: number) => {
    title.textContent = text;
    by.textContent = name;
    player.style.filter = hue ? `hue-rotate(${hue}deg) saturate(1.5)` : '';
    speed(pace);
  };
  const stopAgent = () => {
    if (!agent) return;
    print(orders[0]);
    change(true, false, (runs) => {
      agent = runs;
      working.classList.toggle('stopped', !runs);
      state.textContent = runs ? 'Working…' : 'Stopped';
    });
  };
  /** Opens a pop-up, at a spot in percent of the screen or anywhere. */
  const popup = (x?: number, y?: number) => {
    const [head, text, button] = x === undefined ? popups[opened % popups.length] : clicks[opened % clicks.length];
    opened++;
    const item = document.createElement('div');
    item.className = 'pop';
    // Spread over the screen instead of truly random, so they pile up evenly
    item.style.left = `${x ?? 13 + ((opened * 0.7549) % 1) * 74}%`;
    item.style.top = `${y ?? 14 + ((opened * 0.5698) % 1) * 74}%`;
    for (const [tag, words] of [['b', head], ['p', text], ['span', button]]) item.append(Object.assign(document.createElement(tag), { textContent: words }));
    piles.append(item);
    undos.push(() => item.remove());
  };
  const mischief: Record<Name, (step: number) => void> = {
    cat: (i) => post(['You', typed[i % typed.length]]),
    friend(i) {
      if (i >= confessed.length) return post(['You', '😘'.repeat(i - 2)]);
      post(['You', confessed[i]]);
      queue.push(answers[reply++ % answers.length]);
    },
    toddler(i) {
      const old = [title.textContent!, by.textContent!, i ? shows[(i - 1) % shows.length][2] : 0, i ? shows[(i - 1) % shows.length][3] : 1] as const;
      show(...shows[i % shows.length]);
      undos.push(() => show(...old));
      const level = Math.min(5, 2 + i);
      change(volume.dataset.level ?? '', String(level), (value) => (volume.dataset.level = value));
    },
    coworker: (i) => (i ? print(orders[1 + ((i - 1) % (orders.length - 1))]) : stopAgent()),
    dog(i) {
      const [name, to] = drags[i % drags.length], win = document.querySelector<HTMLElement>(`.win.${name}`)!;
      // By the end, the video window is shut
      if (i === drags.length - 1) change(win.style.opacity, '0', (value) => (win.style.opacity = value));
      change(win.style.transform, to, (value) => (win.style.transform = value));
    },
    parrot: () => popup(),
  };

  setInterval(() => {
    if (stopped()) return;
    // Twice a second: the agent writes, now and then pausing to think
    if (step++ % 2 === 0) {
      video = (video + 1) % LENGTH;
      if (agent) busy++;
      played.textContent = clock(video);
      bar.style.transform = `scaleX(${video / LENGTH})`;
      spent.textContent = `${Math.floor(busy / 60)}m ${String(busy % 60).padStart(2, '0')}s`;
    }
    if (agent && Math.random() < 0.55) print(work[line++ % work.length]);
    // Slack: someone types for a moment, then the message lands
    if (writing && !--writing) {
      typing.style.visibility = 'hidden';
      post(queue.shift()!);
    } else if (!writing && queue.length) {
      writing = open ? 1 : 3;
      typing.style.visibility = 'visible';
      typing.firstElementChild!.textContent = queue[0][0];
    } else if (!open && !writing && ++quiet % 16 === 0) {
      queue.push(chat[(quiet / 16 - 1) % chat.length]);
    }
  }, 500);

  return {
    /** Someone on Slack notices a visitor. Whoever is typing finishes first. */
    notice: (name: Name) => void queue.splice(writing ? 1 : 0, 9, noticed[name]),
    open() {
      open = true;
      before = { video, busy };
      queue.splice(writing ? 1 : 0, 9);
      for (const name in done) delete done[name];
      reply = opened = 0;
    },
    mess(name: Name) {
      done[name] = (done[name] ?? -1) + 1;
      mischief[name](done[name]);
    },
    popup, stopAgent,
    damage: () => undos.length,
    /** Takes back the last bit of mess. False once it's all gone. */
    undo() {
      undos.pop()?.();
      return undos.length > 0;
    },
    close() {
      open = false;
      ({ video, busy } = before);
      queue = [];
      writing = 0;
      typing.style.visibility = 'hidden';
      while (thread.children.length > 9) thread.firstElementChild!.remove();
    },
  };
}
