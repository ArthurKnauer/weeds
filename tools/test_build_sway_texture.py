"""Tests for build_sway_texture. Run from the project root:

    python3 -m unittest discover tools
"""
import re
import tempfile
import unittest
from pathlib import Path

import numpy as np

import build_sway_texture as bs

ALONG, ACROSS = bs.build()


def line_power(field, lines=400, rate=16.0, seconds=64.0, seed=1):
    """Mean periodogram of the signals blades with a 1 Hz resonance see.
    Returns (frequencies in Hz = fractions of the resonance, power)."""
    times = np.arange(int(rate * seconds)) / rate
    signal = blade_signals(field, lines, times, seed)
    window = np.hanning(len(times))
    power = np.abs(np.fft.rfft(signal * window, axis=1)) ** 2
    return np.fft.rfftfreq(len(times), 1.0 / rate), power.mean(axis=0)


def blade_signals(field, lines, times, seed=1):
    """What blades with a 1 Hz resonance see, as the shader samples them:
    random starts, 1 / RESONANCE_CYCLES tiles per second along +-x, drifting
    across by DRIFT_MIN..DRIFT_MAX rows per column either way."""
    rng = np.random.default_rng(seed)
    drift = rng.uniform(bs.DRIFT_MIN, bs.DRIFT_MAX, lines) * rng.choice([-1.0, 1.0], lines)
    directions = np.stack([rng.choice([-1.0, 1.0], lines), drift], axis=1)
    starts = rng.uniform(0.0, 1.0, (lines, 2))
    return bs.sample_lines(field, starts, directions, 1.0 / bs.RESONANCE_CYCLES, times)


class FieldTests(unittest.TestCase):
    def test_unit_normal_channels(self):
        for c in (ALONG, ACROSS):
            self.assertEqual(c.shape, (bs.SIZE, bs.SIZE))
            self.assertAlmostEqual(float(c.mean()), 0.0, places=4)
            self.assertAlmostEqual(float(c.std()), 1.0, places=4)

    def test_channels_independent(self):
        corr = np.corrcoef(ALONG.ravel(), ACROSS.ravel())[0, 1]
        self.assertLess(abs(corr), 0.08)

    def test_seamless(self):
        # Across the wrap the field changes no more than between inner neighbours.
        inner = np.abs(np.diff(ALONG, axis=1)).mean()
        seam = np.abs(ALONG[:, 0] - ALONG[:, -1]).mean()
        self.assertLess(seam, inner * 1.3)

    def test_deterministic(self):
        along, _ = bs.build()
        np.testing.assert_array_equal(along, ALONG)


class SpectrumTests(unittest.TestCase):
    def test_blades_resonate_at_their_frequency(self):
        f, p = line_power(ALONG)
        self.assertAlmostEqual(f[np.argmax(p)], 1.0, delta=0.1)
        peak = p.max()
        # Sharp enough to read as ringing, not noise: well below the peak
        # an octave away, and nothing left past the taper.
        self.assertLess(p[(f > 0.05) & (f < 0.4)].mean(), 0.15 * peak)
        self.assertLess(p[(f > 1.8) & (f < 2.2)].mean(), 0.15 * peak)
        self.assertLess(p[f > bs.TAPER_END + 0.5].max(), 1e-3 * peak)

    def test_motion_does_not_loop(self):
        # After one pass across the tile (16 s at 1 Hz) a blade is in other
        # rows: its motion no longer matches where it was a pass ago.
        rate, period = 16.0, bs.SIZE / bs.RESONANCE_CYCLES
        times = np.arange(int(rate * period * 4)) / rate
        s = blade_signals(ALONG, 200, times)
        lag = int(rate * period)
        corr = (s[:, lag:] * s[:, :-lag]).mean() / (s * s).mean()
        self.assertLess(abs(corr), 0.15)

    def test_across_channel_has_the_same_spectrum(self):
        f, pa = line_power(ALONG)
        _, pc = line_power(ACROSS)
        band = (f > 0.7) & (f < 1.3)
        self.assertAlmostEqual(pc[band].sum() / pa[band].sum(), 1.0, delta=0.15)

    def test_lower_damping_rings_longer(self):
        sharp = bs.line_spectrum(np.array([1.0, 1.3]), damping=0.08)
        soft = bs.line_spectrum(np.array([1.0, 1.3]), damping=0.3)
        self.assertGreater(sharp[0] / sharp[1], soft[0] / soft[1])


class OutputTests(unittest.TestCase):
    def test_exr_round_trip(self):
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / "sway.exr"
            bs.write_exr(path, ALONG, ACROSS)
            along, across = bs.read_exr(path)
        np.testing.assert_allclose(along, ALONG, atol=4e-3)
        np.testing.assert_allclose(across, ACROSS, atol=4e-3)

    def test_committed_texture_is_current(self):
        along, across = bs.read_exr(bs.OUT)
        np.testing.assert_allclose(along, ALONG, atol=4e-3)
        np.testing.assert_allclose(across, ACROSS, atol=4e-3)

    def test_shader_mirrors_constants(self):
        text = (bs.ROOT / "shaders" / "grass_common.gdshaderinc").read_text()
        for name, value in (("SWAY_RESONANCE_CYCLES", bs.RESONANCE_CYCLES),
                            ("SWAY_DRIFT_MIN", bs.DRIFT_MIN), ("SWAY_DRIFT_MAX", bs.DRIFT_MAX)):
            m = re.search(rf"const float {name} = ([0-9.]+);", text)
            self.assertIsNotNone(m, f"{name} missing in grass_common.gdshaderinc")
            self.assertEqual(float(m.group(1)), value, name)


if __name__ == "__main__":
    unittest.main()
