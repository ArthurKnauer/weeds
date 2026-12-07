"""Tests for rgp_read's parsing (the RGP-driving part needs RGP). Run from the project root:

    python3 -m unittest discover tools
"""
import unittest

import rgp_read as rr


class ParseTests(unittest.TestCase):
    def test_numbers(self):
        self.assertEqual(rr.parse_number("254.482 μs"), 254.482)
        self.assertEqual(rr.parse_number("1,270.060 μs"), 1270.06)
        self.assertEqual(rr.parse_number("298 clk"), 298.0)
        self.assertIsNone(rr.parse_number(""))
        self.assertIsNone(rr.parse_number("-"))

    def test_instruction_rows_drop_block_labels(self):
        cells = [["0", "_amdgpu_ps_main", "", "", "", ""],
                 ["1328", "s_waitcnt", "vmcnt(0)", "77", "2.32", "298 clk"],
                 ["1340", "_L23", "", "", "", ""]]
        rows = rr.instruction_rows(cells)
        self.assertEqual(rows, [{"line": 1328, "opcode": "s_waitcnt", "operands": "vmcnt(0)",
                                 "hits": 77.0, "cost": 2.32, "latency_clk": 298.0}])


class SummaryTests(unittest.TestCase):
    def test_kinds(self):
        k = rr.instruction_kind
        self.assertEqual(k("s_waitcnt", "vmcnt(0)"), "wait vmcnt")
        self.assertEqual(k("s_waitcnt", "vmcnt(0) lgkmcnt(0)"), "wait vmcnt+lgkmcnt")
        self.assertEqual(k("v_fma_f32", "v1, v2, v3"), "VALU")
        self.assertEqual(k("image_sample_l", "v[0:2]"), "VMEM issue")
        self.assertEqual(k("s_buffer_load_dword", "s7"), "SMEM issue")
        self.assertEqual(k("s_cbranch_execz", "_L25"), "SALU/branch")
        self.assertEqual(k("exp", "mrt0"), "export")

    def test_summarize_sums_cost_per_kind(self):
        rows = [{"opcode": "v_mul_f32_e32", "operands": "", "cost": 1.5},
                {"opcode": "v_add_f32_e32", "operands": "", "cost": 2.0},
                {"opcode": "s_waitcnt", "operands": "vmcnt(0)", "cost": 3.0},
                {"opcode": "s_nop", "operands": "", "cost": None}]
        self.assertEqual(rr.summarize(rows), [{"kind": "VALU", "cost_pct": 3.5, "instructions": 2},
                                              {"kind": "wait vmcnt", "cost_pct": 3.0, "instructions": 1}])


class PanelTests(unittest.TestCase):
    def test_pairs_by_position_not_list_order(self):
        # The accessibility tree lists labels out of screen order.
        items = [("Duration", 1515, 237), ("Start time", 1515, 201), ("254.482 μs", 1649, 237),
                 ("1,270.060 μs", 1649, 201), ("far right", 1800, 237)]
        self.assertEqual(rr.panel_pairs(items, ["Duration", "Start time"]),
                         {"Duration": "254.482 μs", "Start time": "1,270.060 μs"})

    def test_lanes_per_wave(self):
        self.assertEqual(rr.lanes_per_wave({"Shaded pixels": "554,924", "PS wavefronts": "18,174 (91.41%)"}), 30.53)
        self.assertIsNone(rr.lanes_per_wave({"Shaded pixels": "N/A"}))


if __name__ == "__main__":
    unittest.main()
