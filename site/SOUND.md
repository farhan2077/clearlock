# Website sounds: "The glass"

How the hero sounds, and why. The sounds are made in `src/scripts/synth.ts`, and `src/scripts/sound.ts` decides who gets heard. They're played from `src/scripts/interruptions.ts`.

- **The idea:** the glass is the instrument. Locked, every touch is a small dry tap, and the lock answers with two muted notes going down, "no". Unlocked, the glass is gone and everything piles up. **Lock it** is one heavy clunk, and then nothing. That silence is what Clearlock sells, so keep it empty.
- **Then the work carries on.** After the rewind, the lock's two notes come back turned around, going up. Without them it sounds as if the lock stopped the work too.

## Rules

- **The visitor is always heard, at once, and loudest.** The six on stage are quieter and take turns.
- **Only things touching things:** paws, fingers, beaks, keys, a latch. No meows, barks or voices, which sound cheap made this way. The one joke is a goose, when the video changes.
- **No music, no loops in the background, nothing on hover.** The screen is silent while it's locked.
- **Everything is made by our own code,** like the art: no audio files and no licenses. All of it takes well under a tenth of a second to make.
- **Everything with a pitch is in E-flat,** so it fits together. The mess is the part that doesn't.
- **Low sounds need overtones** (`body` in `synth.ts`): laptop and phone speakers play almost nothing below 200 Hz.

## When there's sound

- Browsers keep a page silent until the first press, so it always starts silent. The speaker button shows what's true: on only once there's something to hear. Turning it off is remembered.
- **The locked show can be heard for 20 seconds after the visitor last did something** to the laptop, fading at the end. It goes on forever, and nobody wants to hear it forever. Clicking elsewhere on the page doesn't start it.
- **Phones only allow sound once a finger lifts.** If the very first thing someone does is hold the lock, the latch waits for the finger. Sounds that would be more than a quarter of a second late are dropped, never queued.
- Pausing silences the show but not the visitor's own presses. A hidden tab is silent. With reduced motion, only the visitor's own actions make a sound. On an iPhone, the silent switch silences the page.

## What plays

| When | Sound (name in `synth.ts`) |
| --- | --- |
| Tapping the locked screen | `tap`, and `no` for the first three in a row |
| Holding the lock | six `pin`s lifting, one by one, each higher. Everyone else goes quiet |
| Letting go early | `slip` |
| Unlocking | `latch` |
| Clicking the unlocked screen | `pop`, going up the scale |
| Pressing Lock it | `press`, then `clunk`. Half as loud when it locks itself |
| Download; the other links | `press`; `tick` |
| Pause; sound on | `tick`, lower to pause and higher to play; `on` |
| A visitor touches the glass | `paw`, `slap`, `finger` or `peck`, with one `no` per visit |
| Turning up | the dog's `paw`s, the coworker's `step`s, the parrot's `flap`s, the cat's `land` |
| The six heads | six `pop`s going up |
| The first two blows | `honk` (the video) and `powerDown` (the agent) |
| The mess | `keys` cat, `thud` dog, `zap` toddler, `send` friend, `bonk` coworker, `ding` parrot |
| The nine pop-ups, Lock it | `pile`, `offer`. Everyone else drops to a quarter |
| The rewind | `tape`, and a `press` when it stops |
| Locked again | `carryOn` |

## Changing something

- **The mess has limits for a reason.** All six together touch the laptop up to 14 times a second, which turns into a rattle. `mess` in `sound.ts` starts sparse, gets denser and louder, and skips what doesn't fit.
- While developing, every sound leaves a mark: `performance.getEntriesByType('mark')` in the console lists what played and when.
- After a change, check that nothing plays between the clunk and the rewind.
