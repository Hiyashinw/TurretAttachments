"""Check the 99A2 yaw/pitch sweep, including every moving sample, before settling."""
import csv
import math
import sys
from pathlib import Path


def verify(folder):
    with (folder / "tracking.csv").open() as f:
        samples = [{k: float(v) for k, v in r.items()} for r in csv.DictReader(f)]
    assert len(samples) == 480 * 3
    assert all(math.isfinite(v) for r in samples for v in r.values())
    log = (folder / "probe.txt").read_text()
    assert "done errors=0" in log and "joint failure" not in log
    long_arm = abs(samples[0]["offz"]) > 5
    for i in range(3):
        rows = samples[i::3]
        assert all(r["id"] == i and r["step"] == t for t, r in enumerate(rows))
        yaw = [r["yaw"] for r in rows]
        dy = [(b - a + 180) % 360 - 180 for a, b in zip(yaw, yaw[1:])]
        assert min(dy) < -7 and max(dy) > 7 and min(dy[:110]) > -0.1
        assert max(abs((r["pitch"] + 180) % 360 - 180) for r in rows) > 20
        pos, angle, org, org_angle = (max(r[key] for r in rows)
                                      for key in ("pos", "angle", "orgPos", "orgAngle"))
        print(folder.name, i, f"peak {pos*1000:.2f} mm / {angle:.3f} deg")
        assert org < (0.02 if long_arm else 0.001) and org_angle < 0.1
        assert pos < (0.06 if long_arm else 0.01) and angle < 1.0
        assert max(r["tarVel"] for r in rows) > 6.0
        assert rows[-1]["tarVel"] < 0.001
    if long_arm:
        assert "PASS live mode switch at 171 rate=0" in log
        assert "PASS live mode switch at 176" in log
        assert "PASS jump bounded" in log and "PASS recovered from reset" in log


if __name__ == "__main__":
    if not __debug__ or len(sys.argv) < 2:
        raise SystemExit("Use python verify_tracking.py <probe run directory> ...")
    for path in sys.argv[1:]:
        verify(Path(path))
