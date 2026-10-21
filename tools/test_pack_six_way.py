"""Tests for pack_six_way. Run from the project root:

    python3 -m unittest discover tools
"""
import unittest

import numpy as np

import pack_six_way as psw


def renders(values, alpha=0.5, shape=(4, 6), sky=0.3):
    """One flat grey render per light and the sky, premultiplied, with the given radiance."""
    out = {}
    values = {**values, psw.SKY: sky}
    for name in psw.LIGHTS + (psw.SKY,):
        px = np.zeros(shape + (4,), np.float32)
        px[..., :3] = values[name]
        px[..., 3] = alpha
        out[name] = px
    return out


class LayoutTests(unittest.TestCase):
    def test_each_light_lands_in_its_channel(self):
        values = {n: 0.05 * (i + 1) for i, n in enumerate(psw.LIGHTS)}
        pos, neg, meta = psw.pack(renders(values))
        for tex, names in ((pos, psw.POSITIVE), (neg, psw.NEGATIVE)):
            decoded = psw.decode(tex, meta["scale"])
            for channel, name in enumerate(names):
                np.testing.assert_allclose(decoded[..., channel], values[name], rtol=0.02)

    def test_alpha_in_pos_linear(self):
        pos, _, _ = psw.pack(renders({n: 0.1 for n in psw.LIGHTS}, alpha=0.25))
        self.assertEqual(pos[0, 0, 3], round(0.25 * 255))

    def test_sky_render_in_neg_alpha_linear(self):
        r = renders({n: 0.1 for n in psw.LIGHTS}, sky=0.6)
        r[psw.SKY][0, 0, :3] = 0.15
        _, neg, meta = psw.pack(r)
        self.assertAlmostEqual(meta["sky_scale"], 0.6, places=5)
        self.assertEqual(neg[1, 1, 3], 255)
        self.assertAlmostEqual(neg[0, 0, 3] / 255 * meta["sky_scale"], 0.15, delta=0.003)

    def test_scale_is_brightest_light(self):
        values = {n: 0.1 for n in psw.LIGHTS}
        values["back"] = 0.4
        pos, _, meta = psw.pack(renders(values))
        self.assertAlmostEqual(meta["scale"], 0.4, places=5)
        self.assertEqual(pos[0, 0, psw.POSITIVE.index("back")], 255)

    def test_missing_light_is_an_error(self):
        r = renders({n: 0.1 for n in psw.LIGHTS})
        del r["top"]
        with self.assertRaises(KeyError):
            psw.pack(r)
        r = renders({n: 0.1 for n in psw.LIGHTS})
        del r[psw.SKY]
        with self.assertRaises(KeyError):
            psw.pack(r)


class EncodingTests(unittest.TestCase):
    def test_srgb_round_trip(self):
        x = np.linspace(0, 1, 256, dtype=np.float32)
        back = psw.srgb_to_linear(psw.encode_srgb(x) / 255.0)
        # 8-bit sRGB keeps dark values: error stays small relative to the value.
        np.testing.assert_allclose(back, x, atol=2e-3, rtol=0.02)

    def test_negative_noise_clamped(self):
        self.assertEqual(psw.encode_srgb(np.float32(-0.01)), 0)


class MipTests(unittest.TestCase):
    def test_colour_averaged_in_linear_light(self):
        # One premultiplied texel next to three empty ones: the mip holds a quarter of
        # its linear colour and alpha, so colour per alpha stays the texel's.
        tex = np.zeros((2, 2, 4), np.uint8)
        tex[0, 0] = (*psw.encode_srgb(np.full(3, 0.4)), 255)
        mip = psw.mip_chain(tex)[1][0, 0]
        self.assertAlmostEqual(mip[3] / 255, 0.25, delta=0.003)
        self.assertAlmostEqual(float(psw.srgb_to_linear(mip[0] / 255.0)), 0.1, delta=0.002)

    def test_levels_halve_down_to_one_texel(self):
        levels = psw.mip_chain(np.zeros((451, 512, 4), np.uint8))
        self.assertEqual([lv.shape[:2] for lv in levels[:3]], [(451, 512), (225, 256), (112, 128)])
        self.assertEqual(levels[-1].shape[:2], (1, 1))

    def test_dds_round_trip(self):
        import os
        import tempfile

        rng = np.random.default_rng(0)
        levels = psw.mip_chain(rng.integers(0, 256, (6, 10, 4), dtype=np.uint8))
        with tempfile.TemporaryDirectory() as d:
            path = os.path.join(d, "t.dds")
            psw.write_dds(path, levels)
            back = psw.read_dds(path)
        self.assertEqual(len(back), len(levels))
        for a, b in zip(back, levels):
            np.testing.assert_array_equal(a, b)


if __name__ == "__main__":
    unittest.main()
