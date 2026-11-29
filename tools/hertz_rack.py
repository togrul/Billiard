"""Reference model of the 8-ball break impact, independent of the game's impulse solver: 16 balls in 2D,
frictionless, Hertzian contacts (F = k d^1.5) with Tsuji damping (c ~ sqrt(m k) d^0.25), which gives the same
restitution at every speed; eta 0.037 gives e = 0.95 between two balls. Integrates the cue ball hitting the rack
and prints the cue ball velocity once all contacts have opened. Compare with: dotnet run --project tools/Kiy.Sim -- --impact nofric
Usage: python3 -I tools/hertz_rack.py [gap_um=20] [offset_mm=0] [E_GPa=5.4] [jitter_um=0] [seed=1] [eta=0.037] [two]
("two": only the cue ball and the head ball, to check the restitution). Jitter larger than half the gap makes
balls start overlapping, so keep it small."""
import math, sys, random

R = 0.028575
m = 0.17
nu = 0.35
gap = float(sys.argv[1]) * 1e-6 if len(sys.argv) > 1 else 20e-6
off = float(sys.argv[2]) * 1e-3 if len(sys.argv) > 2 else 0.0
E = float(sys.argv[3]) * 1e9 if len(sys.argv) > 3 else 5.4e9
jitter = float(sys.argv[4]) * 1e-6 if len(sys.argv) > 4 else 0.0
seed = int(sys.argv[5]) if len(sys.argv) > 5 else 1
e = 0.95
eta = float(sys.argv[6]) if len(sys.argv) > 6 else 0.037
meff = m / 2
two_ball = len(sys.argv) > 7
v0 = 9.6

Estar = E / (2 * (1 - nu * nu))
Reff = R / 2
k = 4.0 / 3.0 * Estar * math.sqrt(Reff)

random.seed(seed)
pitch = 2 * R + gap
row = pitch * math.sqrt(3) / 2
pos = [[0.0, 0.40]]  # cue ball just in front of the apex
vel = [[0.0, v0]]
apexY = 0.46
for r in range(5):
    for i in range(r + 1):
        x = pitch * (2 * i - r) / 2 + random.uniform(-jitter, jitter)
        y = apexY + row * r + random.uniform(-jitter, jitter)
        pos.append([x, y]); vel.append([0.0, 0.0])
# aim: cue ball line passes `off` metres beside the apex centre
pos[0][0] = off
pos[0][1] = apexY - math.sqrt((2 * R + 1e-5) ** 2 - off * off) if off < 2 * R else 0.40
if two_ball:
    pos = pos[:2]; vel = vel[:2]
n = len(pos)
dt = 2e-8 * 10  # 0.2 microsecond
t = 0.0
touching_ever = False
quiet = 0
steps = 0
while t < 0.02:
    f = [[0.0, 0.0] for _ in range(n)]
    anyc = False
    for i in range(n):
        for j in range(i + 1, n):
            dx = pos[j][0] - pos[i][0]; dy = pos[j][1] - pos[i][1]
            d2 = dx * dx + dy * dy
            if d2 >= 4 * R * R:
                continue
            d = math.sqrt(d2); nx = dx / d; ny = dy / d
            delta = 2 * R - d
            ddot = (vel[i][0] - vel[j][0]) * nx + (vel[i][1] - vel[j][1]) * ny  # closing speed
            F = k * delta ** 1.5 + eta * math.sqrt(meff * k) * delta ** 0.25 * ddot
            if F < 0: F = 0
            f[i][0] -= F * nx; f[i][1] -= F * ny
            f[j][0] += F * nx; f[j][1] += F * ny
            anyc = True
    for i in range(n):
        vel[i][0] += f[i][0] / m * dt; vel[i][1] += f[i][1] / m * dt
        pos[i][0] += vel[i][0] * dt; pos[i][1] += vel[i][1] * dt
    t += dt
    steps += 1
    if anyc: touching_ever = True; quiet = 0
    elif touching_ever:
        quiet += 1
        if quiet > 20000: break  # 4 ms with no contact anywhere
ke0 = 0.5 * m * v0 * v0
ke = sum(0.5 * m * (v[0] ** 2 + v[1] ** 2) for v in vel)
print(f"gap {gap*1e6:.0f}um jitter {jitter*1e6:.0f}um offset {off*1e3:.1f}mm E {E/1e9:.1f}GPa: cue ball after impact vx {vel[0][0]:+.3f} vy {vel[0][1]:+.3f} m/s "
      f"(vy/v0 {vel[0][1]/v0:+.3f}), head ball vy {vel[1][1]:+.2f}, energy kept {ke/ke0*100:.1f}%, t {t*1e3:.2f} ms")
