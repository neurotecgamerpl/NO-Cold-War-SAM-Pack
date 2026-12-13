"""One continuous cylindrical UV strip per artwork section. Z uses the unscaled mesh."""
WIDTH, HEIGHT, PAD = 512, 2048, 14
STRIPS = {
    'RoundBooster': (0, -5.3, -2.50),
    'RoundBody': (1, -2.50, 5.18),
    'G_Body': (2, -5.20, 5.60),
    'G_Pod': (3, -5.40, -1.04),
    'PS_Round': (4, -2.63, 2.78),
    'HK_Round': (5, -2.51, 2.56),
    'PT_Round': (6, -2.70, 2.67),
    'ST_Round': (7, -1.095, 1.10),
}

def wrap(name, u, z):
    slot, lo, hi = STRIPS[name]
    x = (slot % 4) * WIDTH + PAD + u * (WIDTH - 2*PAD)
    y = (slot // 4) * HEIGHT + PAD + (hi - z) / (hi - lo) * (HEIGHT - 2*PAD)
    return x / (4*WIDTH), 1 - y / (2*HEIGHT)
