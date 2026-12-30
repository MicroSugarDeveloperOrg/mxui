# Portable shader comparisons

Use the same pre-multiplied sRGB input on each backend. At 256 × 192 the texel
at (x, y) has RGBA bytes (x, y, floor((x + y) / 2), 255). For the second input
use (v, v, v, 255) with v = (17x + 31y) mod 256. Coordinates start at top left.
Render each file at Amount 0.25 and 0.75. Compare every output channel with
the OpenGL reference at the same pixel center, allowing a difference of at
most 3 out of 255. Updating Amount must reuse the compiled program.

Also exercise 150% scale, rounded clipping, two nested layers, nonzero padding,
translucent pixels, a 128 × 96 mask, device recreation, and a failed compilation
(unaltered content and one diagnostic). Record the first compilation separately.
