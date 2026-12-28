# Trial: depth inside the cellar paintings

Built on `bounced-light-trial.md`. Each layer of the cellar moves with the camera as one flat board. The question: does the room look deeper when arches,
niches, pillars and the gates within one painting move by different amounts, without any new painting?

The rules of the fight are not touched. **G** switches it at any moment, `--level` starts with flat paintings.

## What stops it

- Something swims, bends or smears and draws the eye.
- With G off and on, one sees no difference while playing. Then it goes again.

## How it works

`tools/vigil/side-rooms/cellar_deep.py` asks Depth Anything V2 Small (Apache-2.0) how near every spot of a painting is, and writes one grey picture per layer.
The model is only used there; the game and the repository hold the grey pictures.

- **The back wall** is a net of small squares already. Each corner now moves by its own share: at most 0.03 nearer or 0.028 further than before.
- **The far gates** are held at one depth, so their bars stay straight.
- **The foot of the wall** takes the floor just in front along, so that pillars do not bend where they stand.
- **Machines, barrels and arcade** are cut-outs. Inside them the spot of the painting is looked up a little aside; outline and foot stay where they are.

## What was seen

- Pictures at both ends of the cellar, with and without: no torn edge and no hole. Two faults turned up and were mended: bent gate bars and kinked pillar feet.
- The effect is **small**. It shows in the back wall, between the things in front. Inside machines and barrels one hardly sees it.
- Single stones do not move. The model sees rooms and things, not stones.
- Practice fights without a window end as before, with and without.
- Not tested: a real graphics card, and whether it is noticed while fighting.
