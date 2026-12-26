# Trial: a faster fight, and armour that shows how it stands

Written before any code of it. The question is whether exact hits are more fun at the pace of a modern action game, and whether taking a guard's
armour apart can replace the health bar.

Start: `Ruestung.bat`, or `-- --armour`. The game with its fixed camera stays as it is, to compare.

## What it is

- One room, the entrance hall, and one guard in plate. A camera behind the hunter; the mouse looks, and the lantern points where it looks.
- Four things to do: strike, heavy cut, dodge, dazzle with the lantern. No endurance, no styles, no cut drawn with the mouse.
- A blow goes to the height one looks at, so looking down strikes the legs. Nothing else has to be chosen.
- A blow counts where the blade meets the body that is drawn. A dodge has no moment of safety: it helps because the blade passes by.
- **Armour is the health display.** A blow dents the plate where it lands. A plate that has had enough tears and light comes out; the heavy cut takes a torn
  plate off and halves it where the blade went. Under it is the ghost. Every part of him holds a share of his light, and it fades with every hit there.
  He falls when most of it is gone.
- A leg without light limps, the arm without light hangs, the sword arm without light drops the sword.
- **The hunter's health** is a ring around the lantern that gets shorter, and a coat that tears. A bar for both can be switched on, it is off at first.
- **The guard learns one thing:** what the hunter does again and again, one way to answer or one place to hit. His attacks always look and last the same.
  Only what he does about the habit changes. He stops, raises the sword and his eyes flare when he has understood, and he forgets it once the hunter varies.

## What must be true

1. Practice player who varies, with the reaction of a used player: wins 65 to 90 % of 200 fights. The slow beginner: 50 to 80 %.
2. One answer again and again (left, right, back, dazzle), or one place again and again: at most 40 %.
3. Every hit changes something one can see. No blow on the armour is simply swallowed.
4. He never attacks more often than he did before he learned, and no attack changes its time.

## What stops it

- One cannot tell how near he is to falling.
- Hammering the same place is the best one can do.
- To aim the lantern or the heavy cut feels worse than today.

The first two can be measured in part, the third and whether it is fun only by playing.

## What was built, and what was measured

200 fights for each practice player, before anybody has played it:

| Player | Wins | Goal |
|---|---|---|
| varies, used | 86 % | 65 to 90 % |
| varies, slow, 30 % mistakes | 61 % | 50 to 80 % |
| always dodges left / right | 20 % / 33 % | at most 40 % |
| always back / always past him / always dazzles | 0 % | at most 40 % |
| hammers breast or legs without a pause | 0 % | at most 40 % |
| answers well, but strikes only breast, legs or helm | 0 % | at most 40 % |
| left and right in turn | 92 % | none set |
| left and dazzle in turn | 48 % | none set |

He begins 27 to 31 attacks a minute against every one of them. A fight of a practice player lasts 30 to 40 seconds; a person will need longer.

Decided on the way, to be judged by playing:

- The dot in the middle of the picture decides the height of a blow. Tab keeps the view on him; it is off at first.
- A part whose light is gone is air once its plate is off, so a blade passes through to what is behind. Otherwise the arms swallowed most blows.
- A plate that comes off makes him reel only if he has not begun a blow. Otherwise hammering won.
- Whoever dazzles him holds him up. Once he covers his eyes, he strikes again at his own pace, which stays the same.
- The light dazzles in the last 0.48 seconds of a wind-up. For his quick cuts that is nearly all of it.
- The movements are computed from postures, as in the exact duel. The free recorded movements (Quaternius) were not tried.

Known weakness: whoever simply takes turns between two answers is not seen through. He looks for one habit, not for a pattern.

Not tested: whether it is fun, how the mouse feels, and how fast it runs on a real graphics card.
