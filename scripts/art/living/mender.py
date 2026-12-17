"""Bram's continuous beard, shaped and brushed on the same jaw as his smile."""

import numpy as np
import visage
from paint import grain, lay
from studio import bell, fade, mix, pi, rgb


def whiskers(a, x, y, fringe=0):
    """One connected outline from the temples to the upper lip and chin."""
    theta, q = abs(a), abs(x)
    cheek = 149.72 + 0.82 * fade(theta, 0.65, 1.34)
    cheek += 5.46 * fade(theta, 1.04, 1.44)
    cheek += 0.46 * bell(q, 2.3, 1.64)
    cheek -= 0.28 * bell(x, 0, 0.46)
    edge = cheek + fringe - y
    # Leave a curved opening for the lip line. The darker central tuft
    # starts slightly higher up the chin than its neighbouring silver.
    d = y - visage.lip_break(x)
    top = 0.15 + 0.24 * bell(x, 0, 0.49)
    bottom = -1.83 + 0.86 * bell(x, 0, 0.85)
    inner = np.maximum(d - top, bottom - d)
    inner = np.maximum(inner, (q - 3.46 + 0.58 * d * d) * 1.4)
    cover = np.minimum(edge, inner + fringe * 0.54)
    cover = np.minimum(cover, (1.61 - theta + 0.12 * fade(y, 150, 146)) * 8)
    cover = np.maximum(cover, 144.83 - y)
    crest = fade(d, -0.43, 0.61) * fade(q, 4.61, 2.6)
    return cover, crest


def sculpt(p, source):
    # Keep the actual head topology and jaw weights. Changes of expression
    # therefore move the corners and the underside together, even at LOD 2.
    x, y, z = source.T
    a = np.arcsin(np.clip(x / visage.loft(y, visage.WIDTH), -1, 1))
    a = np.where(z < visage.loft(y, visage.CENTER), np.sign(x) * pi - a, a)
    theta = abs(a)
    outline, crest = whiskers(a, x, y)
    weight = fade(outline, -0.27, 0.92)
    # The close-cut cheeks give way to a broad chin rolled under the jaw.
    # The horizontal sections are width, front and centre at the same
    # latitudes as the face cage, before the character's height adjustment.
    low = fade(y, 149.22, 146.74)
    width = visage.loft(y, [0.38, 4.33, 6.65, 7.93, 8.37, 8.58] + visage.WIDTH[6:])
    tip = visage.loft(y, [4.82, 8.17, 10.03, 10.57, 10.38, 10.58] + visage.FRONT[6:])
    center = visage.loft(y, [4.42, 4.04, 2.41, 1.16, 0.55, 0.18] + visage.CENTER[6:])
    wave = np.cos(21 * a + 0.51 * y) + 0.4 * np.cos(34 * a - y)
    p[:, 0] += weight * 0.41 * np.sin(a)
    p[:, 0] = mix(p[:, 0], (width + 0.067 * wave) * np.sin(a), low)
    p[:, 1] += low * (1.23 * (1 - np.cos(a)) - 0.32 + 0.086 * wave)
    p[:, 2] += weight * np.cos(a) * (0.58 + 0.39 * crest + 0.056 * wave)
    p[:, 2] = mix(p[:, 2], center + (tip - center + 0.081 * wave) * np.cos(a), low)
    # The warm smile creases at the outside of the eyes and the nose.
    q = abs(x)
    front = fade(theta, 1.56, 0.77)
    p[:, 2] += front * (
        0.17 * bell(y, 154.27, 0.65) * bell(q, 4.18, 2.12)
        - 0.22 * bell(q, 2.21 + (151.74 - y) * 0.61, 0.59) * bell(y, 150.81, 1.48)
    )


def age_lines(skin, x, y, a):
    """Smile lines and age around the eyes, independent of facial hair."""
    q, theta = abs(x), abs(a)
    front = fade(theta, 1.51, 0.89)

    def line(d, mask, width, amount):
        nonlocal skin
        skin = lay(skin, "87452e", front * amount * mask * bell(d, 0, width))
        skin = lay(
            skin, "ffdcb7", front * amount * mask * bell(d, -1.64 * width, width)
        )

    # Raised eyebrows, a folded lower lid and smile lines rather than
    # uniform texture noise across the face.
    for i in range(2):
        line(
            y - 159.43 - i * 0.78 + 0.024 * q**2 + 0.093 * np.sin(2 * x),
            bell(q, 0, 5.55),
            0.127,
            0.43,
        )
        line(
            q - 0.51 - 0.2 * (y - 157.54) - 0.61 * i, bell(y, 158.24, 0.99), 0.13, 0.33
        )
        line(
            y - 153.97 + 0.44 * i - 0.18 * (q - 3.8) ** 2,
            bell(q, 4.02, 1.68),
            0.124,
            0.52 - i * 0.28,
        )
    for i in range(3):
        line(
            y - 155.21 + 0.135 * i + (q - 5.99) * (0.29 * i - 0.12),
            bell(q, 6.62, 1.0),
            0.084,
            0.64 - i * 0.12,
        )
    line(q - 2.12 - 0.62 * (151.67 - y), bell(y, 150.49, 1.19), 0.154, 0.45)
    line(q - 4.21 + 0.31 * (y - 150.24), bell(y, 150.49, 1.16), 0.176, 0.39)
    skin = lay(
        skin, "db6c42", 0.22 * front * bell(q, 5.35, 1.97) * bell(y, 152.49, 1.29)
    )
    return skin


def finish(skin, x, y, a):
    """Directional whiskers on the same UV island as the mouth."""
    q, theta = abs(x), abs(a)
    skin = age_lines(skin, x, y, a)
    # A part below the nose changes the grain from diagonal into vertical.
    _, crest = whiskers(a, x, y)
    side = (
        a * 8.78
        + 0.14 * np.sin(y * 1.39 + a * 8.54)
        - 0.061 * (y - 148) * np.sin(7 * a)
    )
    comb = mix(side, (y - 149) * 1.89 + 0.87 * q - 0.27 * np.sin(1.52 * q), crest)
    brush = 0.5 * np.sin(comb * 7.1 + np.cos(3 * y)) + 0.5 * np.cos(
        11.6 * comb + 0.22 * y
    )
    fine = np.sin(35.21 * comb + 0.56 * brush) + np.cos(comb * 20.1 + 0.76 * y)
    rough = grain(x, y, 385)
    outline, _ = whiskers(a, x, y, 0.094 * fine + 0.18 * brush)
    salt = 0.25 + 0.54 * bell(theta, 0.34, 0.53) * fade(y, 147.46, 145.27)
    salt += 0.47 * bell(theta, 1.47, 0.37) - 0.31 * bell(q, 0, 0.86) * bell(
        y, 146.6, 1.12
    )
    salt -= 0.28 * crest
    salt += 0.23 * brush + 0.135 * fine + 0.042 * rough
    tuft = mix(rgb("332429"), rgb("e2dbcf"), np.clip(salt, 0, 1)[..., None])
    tuft *= (0.85 + 0.14 * fade(outline, 0, 0.77) + 0.07 * brush)[..., None]
    skin = lay(skin, "5d4340", 0.33 * fade(outline, -0.54, 0.17))
    return lay(skin, tuft, fade(outline, -0.14, 0.19))
