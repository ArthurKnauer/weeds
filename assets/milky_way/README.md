# Milky Way

`milky_way.png`: the light of the stars too faint for `assets/stars/bsc5.txt`, as surface brightness over the
sky (1024 x 512, 8 bit, J2000 equatorial plate carree). Baked by `tools/build_milky_way.py`, which describes the
encoding; read by `scripts/MilkyWay.cs`.

- **Source:** "Deep Star Maps 2020", NASA Goddard Scientific Visualization Studio, Ernie Wright,
  https://svs.gsfc.nasa.gov/4851 (`hiptyc_2020_4k.exr`, `milkyway_2020_4k.exr`; downloaded 2026-12-22).
- **Licence:** a NASA work. NASA's media guidelines (https://www.nasa.gov/nasa-brand-center/images-and-media/):
  its images and texture maps "generally are not subject to copyright in the United States"; NASA is to be
  acknowledged, and must not seem to endorse the user. The page marks no third-party copyright on the maps.
- **Credit:** NASA/Goddard Space Flight Center Scientific Visualization Studio. Star data: Hipparcos-2, Tycho-2,
  Gaia DR2 (ESA/Gaia/DPAC), UCAC3.
- **To know:** NASA drew the faint stars from ESA's Gaia DR2. ESA offers the Gaia *data* under CC BY-NC 3.0 IGO;
  none of that data is here, only NASA's published picture of it, blurred.
- The brightness scale was fitted to the Pioneer 10/11 photometer maps (Gordon et al. 1998, ApJ 498, 522): three
  numbers in the tool, none of their pixels.
