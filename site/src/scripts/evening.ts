// Turns the scroll through "Leave it on" into an afternoon and evening, from 2 PM to 11:30 PM.

const START = 14 * 60;
const MINUTES = 9.5 * 60;
const NAP = 0.4;
const NIGHT = 0.56;

export function startEvening() {
  const section = document.getElementById('leave')!;
  const time = document.getElementById('time')!;
  const jobs = [...section.querySelectorAll<HTMLElement>('.job')].map((el) => ({
    el,
    status: el.querySelector('span')!,
    fill: el.querySelector<HTMLElement>('u i')!,
    from: Number(el.dataset.from) / 100,
    end: Number(el.dataset.end),
  }));

  const show = (p: number) => {
    section.style.setProperty('--p', p.toFixed(4));
    section.classList.toggle('nap', p > NAP);
    section.classList.toggle('night', p > NIGHT);
    const minutes = START + Math.round((p * MINUTES) / 5) * 5;
    time.textContent = `${Math.floor(minutes / 60) - 12}:${String(minutes % 60).padStart(2, '0')} PM`;
    for (const { el, status, fill, from, end } of jobs) {
      const progress = Math.min(1, from + ((1 - from) * p) / end);
      const done = progress === 1;
      fill.style.transform = `scaleX(${progress})`;
      if (el.classList.toggle('done', done) !== (status.textContent === el.dataset.done)) {
        status.textContent = (done ? el.dataset.done : el.dataset.doing)!;
      }
    }
  };

  if (matchMedia('(prefers-reduced-motion: reduce)').matches) return show(1);

  // The day passes over the middle of the scroll, so it starts and ends with a moment to look
  let queued = false;
  const update = () => {
    queued = false;
    const { top, height } = section.getBoundingClientRect();
    const scrolled = -top / (height - innerHeight);
    show(Math.min(1, Math.max(0, (scrolled - 0.04) / 0.86)));
  };
  const queue = () => {
    if (!queued) requestAnimationFrame(update);
    queued = true;
  };
  addEventListener('scroll', queue, { passive: true });
  addEventListener('resize', queue);
  update();
}
