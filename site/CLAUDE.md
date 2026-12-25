# Clearlock website

A static Astro site in `site/`, meant for Cloudflare at `clearlock.farhanbinamin.com`. It isn't online yet, and putting it online needs the owner's go-ahead. The shared rules are in the repo's root `CLAUDE.md`. Colors are in `COLORS.md`.

The decisions below were made with the owner. Don't reverse one without asking first.

## Commands

Run these in `site/`:

```bash
npm install
npm run dev        # http://localhost:4321
npm run build      # into dist/
npm run art -- cat # renders one picture again (all of them without a name)
```

## What the site is for

- **For everyone, not only people at work.** It shows what you get from Clearlock, in everyday and funny situations. No technical features, settings or permissions; those stay on GitHub.
- **Built one step at a time.** The owner approves each section before the next one. The agreed order, and nothing more: the hero, "Leave it on", "Only you get back in" (visitors hold the fingerprint to unlock, peach), Download (all the characters, disappointed, blue). The first two exist. No feature grids, FAQ, how-it-works steps or testimonials.
- **The headline is the owner's:** "Kids. Cats. Coworkers. All blocked."
- **Feel:** bold blue and lime, playful, never cheap. The first site was thrown out as "AI slop", and flat hand-drawn characters were rejected as janky.

## The hero

- **It's exactly one screen,** on desktop and phones, with nothing to scroll. The copy takes the room it needs, and the laptop is sized from what's left (`--fit` in `Stage.astro`), with headroom above the lid for whoever turns up there. After a layout change, check at least 1440 × 900, 1280 × 640, 768 × 1024, 390 × 760, 375 × 553 and 844 × 390.
- **Interruptions play by themselves, in random order, forever** (`src/scripts/interruptions.ts`): cat, dog, toddler, nosy friend, coworker, parrot. The cat is first, then everyone appears once per round. There are no buttons or captions to pick them (the owner's decision).
- **Whatever is on the screen never stops:** the cartoon, the download and the AI agent run straight through every interruption. That's the point of the hero.
- **Being blocked looks like touching glass:** rings spread from the touch, the lock pill shakes and answers back ("Not today, kitty"). No comic bursts.
- **The lock pill sits in the exact center of the laptop's screen,** at every size (the owner's decision). The race car drives below it, so neither covers the other.
- **Visitors are blocked too:** over the screen their pointer becomes the logo, and a click gets "Not you either".
- **A pause button** is there because the motion never ends. With reduced motion turned on, it's a still picture of the cat.
- **The cartoon is our own** (a duck in a racing car). Never show a real video site, brand or show.

## "Leave it on"

- **What it says:** you can walk away. Scrolling turns 2 PM into 11:30 PM (`src/scripts/evening.ts`): the sky and the clock follow the scroll, the three jobs finish one by one, the cat falls asleep, and the room goes dark with the lamp on.
- **The Mac stays locked** the whole time, with the lock pill in the center of the screen.
- **The colors are the pink tint's light and dark pairs** from `COLORS.md`. The room switches between them in one go, never halfway with the scroll, so the text is always readable.
- **It's one screen that stays put** while the page scrolls through it. With reduced motion turned on, it's a still picture of the end: late, and everything done.

## The art

- **Everything is rendered in 3D by our own code,** so it's all lit the same way and there are no licenses to track: `art/scenes.metal` has the shapes and the light, `art/render.swift` renders them to `src/assets/art/*.webp`. It uses only Apple's frameworks, plus `cwebp` (`brew install webp`). Never edit the WebP files by hand.
- **Try changes with `--draft --out <folder>`,** which takes seconds. All pictures at full quality take about 9 minutes on an M4, so render only the ones that changed.
- **Characters have 6 frames** side by side, from resting to touching. `Stage.astro` (`FRAMES`), the script's `steps(6)` and `render.swift` must agree.
- **The laptop's lid faces the camera squarely,** so a live screen lies exactly over the display. Its position is in one place, `.display` in `src/styles/global.css`. If the laptop's shape or camera changes, work it out again.
- The laptop is a plain one with no logo. Never put Apple's logo on it.
