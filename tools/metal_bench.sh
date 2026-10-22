#!/bin/zsh
# GPU times of the grass bench on Metal, measured with Instruments.
#
# Godot's Metal driver has no GPU timestamps, so `--bench` prints 0.000 ms
# on Apple GPUs. This records a Metal System Trace (all processes: Godot
# launched by xctrace never renders) around a normal bench run and reads
# the GPU time per step back from it (tools/metal_bench.py).
#
# Needs Xcode (not only the Command Line Tools) with its license accepted.
#
# Measures only in a known state: on AC power, Low Power Mode off and the
# thermal state nominal (a hot MacBook throttles). It waits for the Mac to
# cool down first, and fails (exit 3) when the thermal state left nominal
# during the run. METAL_BENCH_ANY_STATE=1 skips the checks.
#
# Usage: tools/metal_bench.sh [seconds per step, default 5] [extra game flags...]
#   tools/metal_bench.sh 5 --bench-quick
#   tools/metal_bench.sh 5 --bench-steps=unshaded,anisotropy
set -eu

seconds=${1:-5}
(( $# )) && shift
root=${0:A:h:h}
godot=${GODOT:-/Applications/Godot_mono.app/Contents/MacOS/Godot}
export DEVELOPER_DIR=${DEVELOPER_DIR:-/Applications/Xcode.app/Contents/Developer}
work=$(mktemp -d "${TMPDIR:-/tmp}/metal_bench.XXXXXX")
trap 'rm -rf "$work"' EXIT

if [[ ${METAL_BENCH_ANY_STATE:-0} != 1 ]]; then
    if ! pmset -g batt | grep -q "'AC Power'"; then
        echo "metal_bench: on battery; plug in the power (or METAL_BENCH_ANY_STATE=1)" >&2
        exit 3
    fi
    for (( waited = 0; ; waited += 15 )); do
        state=$(xcrun swift "$root/tools/thermal_state.swift")
        if [[ $state == *" lowpower" ]]; then
            echo "metal_bench: Low Power Mode is on; switch it off (or METAL_BENCH_ANY_STATE=1)" >&2
            exit 3
        fi
        [[ $state == nominal* ]] && break
        if (( waited >= 600 )); then
            echo "metal_bench: thermal state still ${state%% *} after 10 min; not measuring" >&2
            exit 3
        fi
        echo "metal_bench: thermal state ${state%% *}, waiting for the Mac to cool down"
        sleep 15
    done
    echo "conditions: AC power, Low Power Mode off, thermal state nominal at the start"
fi

# Steps the bench runs (GrassBench.FromCommandLine), for the banner's time and the
# trace's length (with a minute to spare; the run stops it earlier).
steps=10
[[ " $* " == *" --bench-quick "* ]] && steps=3
[[ " $* " == *" --bench-breakdown "* ]] && steps=20
for arg in "$@"; do
    [[ $arg == --bench-steps=* ]] || continue
    # with grass, without, again, and each named step (halfscale is two).
    named=(${(s:,:)arg#--bench-steps=})
    half=(${(M)named:#halfscale})
    steps=$(( 3 + ${#named} + ${#half} ))
done
banner_s=$(( steps * (seconds + 1) + 15 ))

xcrun xctrace record --template 'Metal System Trace' --all-processes \
    --output "$work/bench.trace" --time-limit $(( banner_s + 60 ))s > "$work/xctrace.log" 2>&1 &
xctrace=$!
# || true: under set -e a failing kill (xctrace already stopped) or wait
# would end the trap before the rm, leaving ~1.8 GB of trace behind per run.
trap 'kill -INT $xctrace 2>/dev/null || true; wait $xctrace 2>/dev/null || true; rm -rf "$work"' EXIT
# xctrace needs a few seconds before it records.
sleep 5

rc=0
"$godot" --path "$root" --fixed-fps 60 --disable-vsync -- --windowed --bench="$seconds" \
    --banner="Claude: grass bench under Instruments' Metal System Trace (about $banner_s s)" \
    --banner-seconds=$banner_s "$@" > "$work/bench.log" 2>&1 || rc=$?
kill -INT $xctrace
wait $xctrace || true
if (( rc != 0 && rc != 134 )); then  # 134: Godot's quit crash on macOS
    cat "$work/bench.log"
    exit $rc
fi
grep -E "SHADER ERROR|^ERROR" "$work/bench.log" | sort | uniq -c || true
grep -E "^(blades|segment tiers|budget)" "$work/bench.log" | grep -v "^budget" || true

xcrun xctrace export --input "$work/bench.trace" \
    --xpath '/trace-toc/run[@number="1"]/data/table[@schema="metal-gpu-intervals"]' > "$work/gpu.xml"
python3 -I "$root/tools/metal_bench.py" "$work/gpu.xml" "$work/bench.log" "$seconds" || rc=$?

# The trace logs the thermal state throughout: a run that left nominal
# measured a throttled GPU.
states=$(xcrun xctrace export --input "$work/bench.trace" \
    --xpath '/trace-toc/run[@number="1"]/data/table[@schema="device-thermal-state-intervals"]' |
    grep -o '<thermal-state [^>]*fmt="[^"]*"' | sed 's/.*fmt="//; s/"$//' | sort -u | tr '\n' ' ' || true)
echo "thermal state during the run: ${states:-unknown}"
if [[ ${METAL_BENCH_ANY_STATE:-0} != 1 && $states != "Nominal " ]]; then
    echo "metal_bench: the thermal state left nominal during the run; the times are not comparable" >&2
    exit 3
fi
exit $rc
