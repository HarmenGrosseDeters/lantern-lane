# Trial: light that bounces in the painted cellar

Built on `cellar-life-trial.md`. Today light goes straight from a lamp to a stone, and everything else gets the same dim ambient. The question: does the room
look better when lit things light each other, and can that be had in a painted room that is only flat?

The rules and the timing of the fight are not touched. This is about the look only. **L** switches it at any moment, `--direct` starts without it, **F3** shows what it costs.

## The idea

Radiance Cascades (Sannikov; for the plane also Freeman, Sannikov and Margel, arXiv 2505.02041) find the light that reaches every place of a plane from all sides, at
the same cost for one lamp or a thousand. But the plane knows only "free" and "solid", and our cellar has layers.

So nothing here is quite solid. Every layer is a **mist whose thickness says how near it is to the fighters**: the back wall is thin, light passes in front of it; the
boiler is thicker; pillars and bodies nearly stop the light. What is lit gives light into that mist, in its own colour. The rest is the usual method.

## What stops it

- With L off and on, one hardly sees a difference.
- It costs more than about 3 ms for one picture on Harmen's laptop.
- Hunter, guard or a blade are harder to tell from the room than before.

## How it works

1. Three small pictures (416 x 224, a quarter of 1280 x 720 with a margin around it) say what shines: the layers as they are lit, with their thickness; the two fighters
   as they are drawn; and everything that glows by itself: sparks, the glass of the lantern, the guard's eyes.
2. `BouncedLight` makes the mist of them: for every point the light it gives, and how much it takes away. Thickness for one metre: wall 0.3, floor 0.8, machines 1.8,
   barrels 2.2, arcade 3, bodies 4.
3. Four rings of rays (16, 64, 256 and 1024 directions, each ring four times as long and on a net twice as coarse) are walked through the mist, from far to near. The result is one
   small picture of the light from all sides and one of the side from which most of it comes.
4. The layers and figures add it with their relief, and a little of it hangs in the air before the back wall. The even light of the room is 30 % weaker instead. The next picture's
   light starts from the result, so light goes round several times.

It is written from the papers' idea; no code was taken over. It needs Forward+ (compute shaders). With `Einfache Grafik.bat` it stays off, and the room looks as before.

## What was seen and measured

- The picture changes clearly, most of all at blows and near the lantern. The blue night behind the gates stays blue. In the first try the lit air turned it grey, so there is less of that now.
- Practice fight, 11 seconds with and without: the brightness jumps no more from picture to picture than before, so no flicker was found.
- Three whole fights without a window end as before, and nothing in `Vigil.Core` was touched. All keys were tried in an exported Linux build.
- **Time on a real graphics card:** one F3 reading on an RTX 2000 Ada laptop, from a screenshot of a fight on 28 December 2026, shows 0.82 ms for bounced light, 2.90 ms for the rest, and 60 pictures a second.
  That is below the 3 ms. Other graphics cards were not measured.
- After playing it, Harmen said it looks better and can be merged, so it stays.
- Known limits: the light is one picture late, it is coarse (eight pixels), and all layers at one place of the picture get the same light. `--lightmap` shows it alone.
