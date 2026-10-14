# Analytic terrain slope

**Change:** review item 3, short term. The terrain normal took four extra
`world_height` evaluations (central differences, ±0.6 m) on top of the height
itself. `world_height_d` in `shaders/world.gdshaderinc` returns the height and
its exact slope from one evaluation: value noise with its gradient, carried
through the fBm octaves by the chain rule. Grass, flower cards and terrain
each call it once per vertex. `world_height` and `world_value_noise` are now
its `.x`, so there is one implementation (the compiler drops the unused
gradient). The heights are unchanged: the CPU parity errors are the same to
the last digit.

New test: `GPU world_height_d slope matches finite differences` (central
differences of the CPU mirror, 3 regions, both axes).

**Bench:** `--fixed-fps 60 --disable-vsync -- --bench=5`, RX 6800, 1600×900,
default spawn. GPU medians, two runs each; noise about 0.01 ms.

|                                | before        | after         |
|--------------------------------|---------------|---------------|
| grass                          | 1.837 / 1.839 | 1.622 / 1.607 |
| frame without grass            | 1.274 / 1.272 | 1.232 / 1.230 |
| frame with grass               | 3.111 / 3.111 | 2.854 / 2.837 |

Grass is about 12 % cheaper. The frame without grass also drops by 0.04 ms:
the terrain and the flowers use the same function. The whole frame is 8 %
cheaper.

**Image:** 2 889 of 1.44 M pixels differ, by at most 1/255. That's the exact
slope against finite differences, which smoothed it over 1.2 m: invisible.

The first after screenshot was useless: screenshot runs still took mouse
input, and a mouse move turned the camera to the sky. Screenshot runs now
disable player input like the bench does.
