# To do / to check

- **Flowers in the grass canopy.** Grass blades are shaded by their depth
  below the surrounding grass (`grass_light_at_depth`). The flower cards
  still use their own height fraction (`grass_light_at_fraction`, with
  `occlusion_top`). A flower standing in tall grass should be shaded by the
  grass canopy. Its material would need the grass's `blade_height`,
  `height_spread`, `height_noise_size` and `dry_growth`, copied like
  `Terrain.CanopyParameters`. Then compute the depth from the grass canopy
  height at the card's root.
