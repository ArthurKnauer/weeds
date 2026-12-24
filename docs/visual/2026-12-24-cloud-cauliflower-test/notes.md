# How much cauliflower is in today's cloud noise? (2026-12-24)

Step 2.1 of `docs/clouds-realism-todo.md`. A look-only test: nothing shipped changes, no bench. RX 6800, 1600x900.

## Answer

**Quite a lot of round bulges, about 80 to 240 m across. Few crisp creases, and nothing finer.** They are hidden by the soft density
edge, not by the octave warp or the curl.
- The edge is so soft that one sees about 180 m into the cloud at the outline (35 px from 90 to 10 % brightness on the tower's
  sunny side). The bulges are smaller than that, so they blur away. With a 64x steeper edge it is 3 to 5 px.
- The octave warp does not hide them. With a steep edge its third octave adds the smaller bulges on the big ones.
- The curl is already off today: `curl_strength` is 0 by default.

It is not real cauliflower yet: the hollows are soft dimples, not sharp creases, and there are only about two sizes. Close up
it looks like popcorn or kneaded dough.

## Variants

Two views, same pose, seed and time for all. `tower`: sun from the right at 16.5 h, cloud 3.1 to 3.6 km away (5 to 6 m per pixel).
`bank`: another cloud, 18 h, 4.1 to 5.9 km (7 to 9 m per pixel). Distances from the shift between two pictures 200 m apart.

| | change | what it shows |
|---|---|---|
| a | today | soft, a few faint lumps |
| b | octave warp off | the same, smoother still: the small frays are gone |
| c | b, curl off | pixel for pixel b |
| d | c, edge 64x steeper | **the big jump:** round bulges of 160 to 240 m, grainy |
| e | d, 2 m steps, no interlace | the grain is gone, same shapes, more of the distant clouds |
| f | e, 24 sun samples | relief on the lit faces too, not only near shadows |
| g | a with e's steps | as a |
| h | a with f's steps and sun samples | as a |
| i | f with the octave warp on | smaller bulges on the big ones, but frayed and streaky |
| j | a, edge 64x steeper, nothing else | most of i's shapes at the game's steps, grainy, flat lit faces |
| k | f, third octave without the bending | **closest to cauliflower:** bulges of 80 to 140 m on the bigger ones |
| z | a, unsharp mask and contrast curve on the picture | no bulges: halos and darker sky |

`tower-crops.jpg`, `bank-crops.jpg`: 1:1 crops of all but g. Sizes are read off the crops by eye.

Mean difference in grey levels of 255 (upper 760 rows), tower / bank: a to b 1.0 / 1.6, b to c 0 / 0, **c to d 9.6 / 10.7**,
d to e 2.6 / 2.5, e to f 7.7 / 8.7, a to g 1.7 / 0.6, g to h 0.5 / 0.8.

## Findings

- **What mattered most:** the edge. Then the sun samples: today's first one reaches about 260 m, longer than the bulges, so they
  hardly shade themselves. More samples or shorter steps do nothing on today's soft clouds (g, h).
- **Why the edge is soft:** density rises straight with the noise, which changes slowly (a base texel is 130 m).
- **What the texture allows:** it is 128 texels wide, 8 bit. A texel is 130 m in the base shape, 14 m in the detail (1.8 km tile),
  4.7 m in the third octave (600 m tile). But 99 % of its variation is in waves of 8 texels or longer: about 110 m in the
  detail, 40 m in the third octave. Metre-sized detail and sharp creases need another texture.
- **Sharpening the picture is no substitute** (one setting tried): the bulges aren't in the picture to be sharpened.

## Limits

- The steep edge makes clouds denser, with hard dark blue shadows. The lighting is not tuned for it, so judge the shapes, not the
  light. A game version would need less steepness: 16x (one look, not kept) also showed bulges, softer.
- Size: the outline stays close to today's. Cloud pixels fall from 20.1 to 17.1 % (tower) and 29.6 to 28.5 % (bank), but this
  count misses blue shadows: e to f lowers it too, with the same density. Starting the density later (0.015, 0.03) brought out more
  bulges but shrank the cloud clearly, so it was not used.
- Steps are short enough: 1 m instead of 2 changes f by 0.04 levels on average, 5 at most. 48 sun samples instead of 24: 0.3 on
  average, 0.9 % of the pixels by more than 8. Both checked on the tower only.
- Two clouds, one coverage, stills only. Flicker and cost not looked at; f took 23 s per picture instead of 9, h 75 s.
- From e on also off: interlacing, growing steps, the minimum step for far pixels. The fade of detail with distance stays on.
- The clouds stand still in all variants. With today's drift the tower looks as soft (one picture, not kept).

## Setup

Run in a copy of the project with `test.patch`, since another session was using this one; no source here was changed. Without the
patch, variant a is the same pixel for pixel. The patch needs an import (`<godot> --headless --path . --import`) and uses spare values:
- `layer.curl_noise_scale` below 1000: the edge's steepness (whole part) and where the density starts (fraction).
- `cloud_step_size` below 10: steps don't grow, and the light is shaped as at 10 m (otherwise shorter steps darken it).
- `layer.octave_warp=10`: the third octave without bending.

```
XDG_DATA_HOME=<scratch> <godot> --path <copy> --fixed-fps 60 -- --windowed --background --banner="Claude: cloud detail test" \
  --banner-seconds=12 --screenshot=<png> --height=2800 --cloud-coverage=0.5 <view> --volumetric3=<variant>
tower: --sun=16.5,6,48 --cloud-seed=542 --yaw=192 --pitch=14 --pos=0,3500
bank:  --sun=18,6,48 --cloud-seed=7 --yaw=180 --pitch=12 --pos=0,2000

STILL=meadow.drift_base=0,meadow.morph_base=0
EDGE=layer.curl_noise_scale=64.0
STEPS=cloud_step_size=2,near_step_size=10,far_step_size_offset=0,step_footprints=0,max_steps=8000,interlace=1
SUN=light.shadow_samples=24,light_step_growth=1.2
a: $STILL                              b: $STILL,layer.octave_warp=0       c: b,layer.curl_strength=0
d: c,$EDGE                             e: d,$STEPS                         f: e,$SUN
g: a,$STEPS                            h: g,$SUN                           i: a,$EDGE,$STEPS,$SUN
j: a,$EDGE                             k: i,layer.octave_warp=10
z: magick a.png -unsharp 0x12+2.5+0 -sigmoidal-contrast 6x72% z.png
```

No shader errors or warnings in any run.
