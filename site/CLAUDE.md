# Clearlock website

A static Astro site in `site/`, built on Cloudflare Workers (Worker `clearlock-web`, Git integration on push, root directory `site`) at `clearlock.farhanbinamin.com`. Going live needs the owner's go-ahead. `.nvmrc` pins Node 24 because Astro needs 22.23.4+. The shared rules are in the repo's root `CLAUDE.md`. Colors are in `COLORS.md`, sounds in `SOUND.md`.

The decisions below were made with the owner. Don't reverse one without asking first.

## Commands

The site uses **bun** (the owner's decision): `bun.lock` is the only lock file, so don't run `npm install` there. Bun still runs Astro on Node, so Node 24 has to be the one in the terminal. `bunfig.toml` makes bun run scripts in its own shell, because macOS's bash can read `~/.bashrc` and put an older Node in front; keep it.

Run these in `site/`:

```bash
bun install
bun run dev        # http://localhost:4321
bun run build      # into .cloudflare/output/
bun run art cat    # renders one picture again (all of them without a name)
```

## Deploying

- **Everything runs on bun and Cloudflare's `cf` tool,** not npm or Wrangler. A push to `main` makes Cloudflare build and deploy it. Its dashboard (the Worker's Settings > Build) has to say: build command `bun run build`, deploy command `bunx cf deploy --prebuilt`, root directory `site`.
- **The adapter builds into `.cloudflare/output/`,** and `cloudflare.config.ts` holds the Worker's settings. Don't add a `wrangler.jsonc` or use `wrangler deploy`: Wrangler refuses to deploy this kind of build.
- **It's one static page:** no image service and no KV database (`astro.config.mjs`), so a deploy adds nothing to the Cloudflare account.
- **Before pushing a change to any of these, test it:** `bun run build && bunx cf deploy --prebuilt --dry-run` has to read about 30 files. A dry run doesn't catch everything, so check the build on GitHub and the live site after the push. A failed deploy leaves the previous version online.
- The custom domain is set in Cloudflare's dashboard, not in these files. `cf` only changes domains that `cloudflare.config.ts` lists, so it leaves it alone.

## What the site is for

- **For everyone, not only people at work.** It shows what you get from Clearlock, in everyday and funny situations. No technical features, settings or permissions; those stay on GitHub.
- **Only the hero for now** (the owner's decision). The second section, "Leave it on", was built and then taken out; it's in commit `deace94` if it's wanted again. Don't add a section until the owner asks for it, and the owner approves each one before the next. No feature grids, FAQ, how-it-works steps or testimonials.
- **The headline is the owner's:** "Kids. Cats. Coworkers. All blocked."
- **Feel:** bold blue and lime, playful, never cheap. The first site was thrown out as "AI slop", and flat hand-drawn characters were rejected as janky.

## The hero

- **It's exactly one screen,** on desktop and phones, with nothing to scroll. The copy takes the room it needs, and the laptop is sized from what's left (`--fit` in `Stage.astro`), with headroom above the lid for whoever turns up there. After a layout change, check at least 1440 × 900, 1280 × 640, 768 × 1024, 390 × 760, 375 × 553 and 844 × 390.
- **Interruptions play by themselves, in random order, forever** (`src/scripts/interruptions.ts`): cat, dog, toddler, nosy friend, coworker, parrot. The cat is first, then everyone appears once per round. There are no buttons or captions to pick them (the owner's decision).
- **Each visit is a small scene of its own** (`cast` in `src/scripts/cast.ts`): turning up, a wind-up before each touch, a reaction to being blocked (the cat's ears go flat, the dog tilts its head, the toddler pouts, the coworker looks at you, the parrot cocks its head) and leaving. While developing, `/?who=dog` plays only the dog.
- **Touches land where the rings start.** `hit` in `cast.ts` is where the paw, finger or beak is in the touch picture. After changing a pose, a size or a position, check it again.
- **While it's locked, whatever is on the screen never stops:** the video, the coding agent and the chat run straight through every interruption (`src/scripts/desk.ts`). That's the point of the hero.
- **The screen looks like a real desktop** (the owner's decision): YouTube playing, Slack open and a coding agent at work, all made up and drawn by us in `Screen.astro`. Someone on Slack notices each visitor ("is there a cat on your laptop?"). On phones the video fills the screen and the other two sit on top of it.
- **Being blocked looks like touching glass:** rings spread from the touch, the lock pill shakes and answers back ("Not today, kitty"). No comic bursts.
- **The lock pill sits in the exact center of the laptop's screen,** at every size (the owner's decision). The race car stays clear of it (left of it, or below it on phones), so neither covers the other, and it never covers the agent's "Working" line.
- **Visitors are blocked too:** over the screen their pointer becomes the logo, and a click gets "Not you either". The pill is the one thing that responds.
- **Holding the pill unlocks it, and then everything goes wrong** (the owner's idea and flow): it shows what happens without Clearlock.
  1. Hold the fingerprint for about a second, with a pointer, a finger, or Space or Enter. A quick click only says "Hold to unlock".
  2. A quiet second, then all six peek in and rush the laptop at once (`mob` in `cast.ts`). Every touch makes a mess (`mischief` in `desk.ts`), and the visitor's clicks do too. The agent gets stopped, the video changes, Slack gets nonsense, windows get dragged off.
  3. After about 8 seconds the screen is buried in pop-ups and a big **Lock it** button appears. The visitor pressing it is the ending the owner chose; if nobody does, it locks itself after 6 seconds, so the page never stays broken.
  4. Everyone bounces off the glass and runs, the screen rewinds like a tape ("Let's try that again, locked"), and the ordinary show goes on. It can be unlocked again anytime.
  - **The rewind must look like a tape rewinding.** Clearlock can't undo anything, so the page must never suggest it does.
  - **Only the visitor can start it.** Left alone, the hero shows the lock working.
  - Every change to the screen while it's unlocked has to add its own undo in `desk.ts`, or the rewind leaves it behind.
  - All six have their own places while it's unlocked (`.rig.open` in `Stage.astro`).
- **"Built by Farhan Bin Amin"** links to `farhanbinamin.com` (the owner's request). It's small plain text that only gets its underline when pointed at or focused. It sits in the bottom left corner; on phones and short windows, where the laptop and its visitors take that corner, it's under the name at the top.
- **Every interaction has a sound** (the owner's request), made by our own code. `SOUND.md` has the idea, the rules and what plays when; read it before adding or changing one. The speaker button sits beside the pause button and stays there with reduced motion.
- **A pause button** is there because the motion never ends. With reduced motion turned on, it's a still picture of the cat, and unlocking goes straight to a still picture of the mess, which stays until it's locked.
- **The video is our own cartoon** (a duck in a racing car), and so are the people, channels and messages. YouTube and Slack are the only real names; never show a real video, show, person or company.

## The art

- **Everything is rendered in 3D by our own code,** so it's all lit the same way and there are no licenses to track: `art/scenes.metal` has the shapes and the light, `art/render.swift` renders them to `src/assets/art/*.webp`. It uses only Apple's frameworks, plus `cwebp` (`brew install webp`). Never edit the WebP files by hand.
- **Try changes with `--draft --out <folder>`,** which takes seconds. All pictures at full quality take about 17 minutes on an M4, so render only the ones that changed.
- **Each character is one strip of pictures:** 13 from resting through the wind-up to the touch, one with the eyes shut, then extras (tail, gaze, wing beats) and three for the reaction. `poses` in `render.swift`, `frames` in `Stage.astro` and the names at the top of `cast.ts` must agree. A strip can't be wider than 16,383 pixels, WebP's limit.
- **Small screens get a half-size copy** of each strip, made by the build.
- **The laptop's lid faces the camera squarely,** so a live screen lies exactly over the display. Its position is in one place, `.display` in `src/styles/global.css`. If the laptop's shape or camera changes, work it out again.
- The laptop is a plain one with no logo. Never put Apple's logo on it.
