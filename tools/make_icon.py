from PIL import Image, ImageDraw

S = 1024
img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
draw = ImageDraw.Draw(img)

# Rounded-square gradient background.
radius = int(S * 0.22)
top = (79, 70, 229)
bottom = (124, 58, 237)
for y in range(S):
    t = y / (S - 1)
    color = tuple(int(top[i] * (1 - t) + bottom[i] * t) for i in range(3))
    draw.line([(0, y), (S, y)], fill=color + (255,))

mask = Image.new("L", (S, S), 0)
ImageDraw.Draw(mask).rounded_rectangle([0, 0, S - 1, S - 1], radius=radius, fill=255)
img.putalpha(mask)

# Clock body.
cx, cy = int(S * 0.51), int(S * 0.55)
r = int(S * 0.27)
ring = int(S * 0.055)
draw.ellipse([cx - r, cy - r, cx + r, cy + r], outline=(255, 255, 255, 255), width=ring)

# Stopwatch stem and side buttons.
stem_w = int(S * 0.085)
draw.rounded_rectangle(
    [cx - stem_w // 2, cy - r - int(S * 0.105), cx + stem_w // 2, cy - r + int(S * 0.025)],
    radius=stem_w // 2,
    fill=(255, 255, 255, 255),
)
button = int(S * 0.045)
draw.rounded_rectangle(
    [cx + r - int(S * 0.035), cy - r - int(S * 0.02),
     cx + r + int(S * 0.085), cy - r + int(S * 0.06)],
    radius=button,
    fill=(255, 255, 255, 255),
)

# Hands.
hand = int(S * 0.028)
draw.rounded_rectangle(
    [cx - hand // 2, cy - int(r * 0.57), cx + hand // 2, cy + int(S * 0.015)],
    radius=hand // 2,
    fill=(255, 255, 255, 255),
)
draw.rounded_rectangle(
    [cx - int(S * 0.012), cy - hand // 2, cx + int(r * 0.48), cy + hand // 2],
    radius=hand // 2,
    fill=(255, 255, 255, 255),
)
draw.ellipse(
    [cx - int(S * 0.036), cy - int(S * 0.036), cx + int(S * 0.036), cy + int(S * 0.036)],
    fill=(255, 255, 255, 255),
)

# Small mint "play" accent at lower-right of the clock.
ax, ay = int(S * 0.735), int(S * 0.745)
ar = int(S * 0.09)
draw.ellipse([ax - ar, ay - ar, ax + ar, ay + ar], fill=(52, 211, 153, 255))
tri = [(ax - ar * 0.28, ay - ar * 0.45), (ax - ar * 0.28, ay + ar * 0.45), (ax + ar * 0.48, ay)]
draw.polygon(tri, fill=(17, 24, 39, 255))

img = img.resize((256, 256), Image.LANCZOS)
img.save("src/GameTimeGuard.App/Assets/app.ico", format="ICO",
         sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])
img.save("src/GameTimeGuard.App/Assets/app.png")
print("icon written")
