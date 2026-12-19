# SunshineClouds3 (vendored)

- Source: https://github.com/Bonkahe/SunshineClouds3, folder
  `addons/SunshineClouds3/`
- Commit: `6d2d09a` (2026-11-13), plugin version 0.3 (early development:
  the upstream repository has this one commit)
- License: MIT, © 2025 David House (`LICENSE.txt`, copied from the root of
  the source repository)
- Left out: the upstream demo scenes and project files outside the addon
  folder

The commit that added this folder holds the upstream files unchanged, plus
this file and `LICENSE.txt`; every change of ours is a later commit. Our
changes against upstream:

    git log --oneline -- addons/SunshineClouds3

How the project uses it: `docs/volumetric-clouds.md`.

To update: diff the new upstream version against `6d2d09a`, copy it over in
one "update vendor" commit, then re-apply our changes and update the commit
above.

## Our changes

None yet.
