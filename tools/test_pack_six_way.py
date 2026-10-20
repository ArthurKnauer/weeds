"""Tests for pack_six_way. Run from the project root:

    python3 -m unittest discover tools
"""
import unittest

import numpy as np

import pack_six_way as psw


def renders(values, alpha=0.5, shape=(4, 6)):
    """One flat grey render per light, premultiplied, with the given radiance."""
    out = {}
    for name in psw.LIGHTS:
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

    def test_alpha_in_both_textures_linear(self):
        pos, neg, _ = psw.pack(renders({n: 0.1 for n in psw.LIGHTS}, alpha=0.25))
        self.assertEqual(pos[0, 0, 3], round(0.25 * 255))
        self.assertEqual(neg[0, 0, 3], round(0.25 * 255))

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


class EncodingTests(unittest.TestCase):
    def test_srgb_round_trip(self):
        x = np.linspace(0, 1, 256, dtype=np.float32)
        back = psw.srgb_to_linear(psw.encode_srgb(x) / 255.0)
        # 8-bit sRGB keeps dark values: error stays small relative to the value.
        np.testing.assert_allclose(back, x, atol=2e-3, rtol=0.02)

    def test_negative_noise_clamped(self):
        self.assertEqual(psw.encode_srgb(np.float32(-0.01)), 0)


if __name__ == "__main__":
    unittest.main()
