# Cloud phase function by droplet size (2026-12-23)

sky-todo section 3, "Cloud phase function". RX 6800, 1600x900, `--fixed-fps 60 -- --windowed --background`; both sides with the
new low-sun tint (`../2026-12-23-cloud-low-sun-tint/`).

**What:** the direct sun's single scattering by Jendersie and d'Eon, "An Approximate Mie Scattering Function for Fog and Cloud
Rendering", SIGGRAPH 2023 Talks (https://doi.org/10.1145/3587421.3595409, equations 2 to 7, read from the paper): a blend of
Henyey-Greenstein and Draine whose four parameters follow from the droplets' diameter, 5 to 50 µm. Shader
`cloud_droplet_phase()` in `shaders/cloud_light.gdshaderinc`, fit `CloudLight.DropletFit`.

**Control:** `meadow.droplet_diameter`, µm; 0 = off, the default, today's image (0 px differ in the four poses checked: noon, backlit,
sunset side, dusk); 1 to 5 count as 5.

**No light counted twice:** it replaces the three-lobe single scattering (and upstream's primary lobe when the scattering orders are
turned down), and the backlit glow's silver lobe, which stands for the same forward peak. The second and third orders and the glow
through thick cloud, light scattered many times, stay.

## Result: off by default

At 20 µm, against off (mean of a fixed rectangle, 8-bit luminance):

| pose | underside | lit side or top |
|---|---|---|
| noon | 136.4 -> 135.4 | 195.2 -> 190.3 |
| golden hour, side | 104.6 -> 98.6 | 112.0 -> 100.7 |
| backlit | 49.7 -> 48.2 | 170.3 -> 164.1 |
| sunset, toward the sun | 38.0 -> 34.9 | 119.7 -> 117.3 |
| sunset, side | 81.3 -> 70.6 | 122.2 -> 95.3 |
| sunset, sun behind | 35.1 -> 31.7 | 100.3 -> 78.7 |
| dusk, toward the sun | 19.1 -> 18.8 | 83.8 -> 82.4 |
| dusk, side | 41.8 -> 37.6 | 63.5 -> 49.5 |
| full moon | 4.4 -> 4.3 | 63.2 -> 63.4 |

Droplets send nearly all single-scattered light forward, so clouds beside and opposite the sun get darker and flatter, undersides
too, and the gain is only a tighter glow within a few degrees of the sun, small behind these thick clouds. 8 and 50 µm look nearly
the same as 20 in the backlit pose. The old lobes give the sides more light than single scattering does, which stands in for the
multiple scattering we only approximate; the droplets would need more of that (postponed,
`docs/clouds-indirect-light-todo.md`) to look right.

## Cost (`--bench=5 --bench-quick --clouds=on`, GPU ms, two runs)

| | frame without grass | with grass | grass (budget 0.52) |
|---|---|---|---|
| before this change | 3.273, 3.280 | 3.785, 3.788 | 0.512, 0.508 |
| off | 3.280, 3.291 | 3.789, 3.796 | 0.509, 0.505 |
| on, 20 µm | 3.289, 3.280 | 3.790, 3.790 | 0.501, 0.509 |

No cost beyond the noise (~0.01): the phase is worked out once per ray.

## Tests

Integrates to 1 over the sphere within 0.001 at 96 diameters; forward peak grows with the droplets; the fit against the paper's
equations worked out apart; shader against C# within 0.2 %; the F7 row, its default and saving. A running sunset with it on, with and
without the long sun path: no new step.
