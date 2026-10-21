# SunshineClouds2 (vendored)

- Source: https://github.com/Bonkahe/SunshineClouds2, folder
  `addons/SunshineClouds2/`
- Commit: `a73a80b` (2026-09-05), plugin version 2.7
- License: MIT, © 2025 David House (`LICENSE` in the source repository,
  copied below)
- Left out: `.vs/` (a Visual Studio cache committed upstream by accident)

The commit that added this folder (`0eea721`) holds the upstream files
unchanged; `8194a2e` only adds Godot 4.7's import defaults to the `.import`
files; every change of ours is a later commit. Our patch against upstream:

    git log --oneline -- addons/SunshineClouds2
    git diff 8194a2e -- addons/SunshineClouds2

How the project uses it: `docs/volumetric-clouds.md`.

To update: diff the new upstream version against `a73a80b`, copy it over in
one "update vendor" commit, then re-apply our changes and update the commit
above.

## Our changes

- **Alligator detail** (2026-10-21, off by default): exports in the
  "Alligator Detail" group of `SunshineClouds.gd`, 12 floats appended to
  `GenericData` (`CloudsInc.comp`, the UBO grows from 256 to 304 bytes),
  the noise at binding 18, and `coarseShape` / `alligatorDetail` in
  `SunshineCloudsCompute.glsl`'s `sampleScene`. Marked "Meadow patch".
  `docs/visual/2026-10-21-alligator-volumetric/notes.md`.

## License

MIT License

Copyright (c) 2025 David House

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
