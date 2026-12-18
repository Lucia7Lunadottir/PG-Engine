"""Цвет света по температуре — та же формула, что в движке (PG.Core/LightPhysics.Temperature): кривая чёрного тела
(приближение Кристека), самый яркий канал = 1. Здесь — для полосы под ползунком «Temperature» и образца цвета."""


def linear(kelvin):
    temperature = min(max(float(kelvin), 1000.0), 40000.0)
    chroma_u = (0.860117757 + 1.54118254e-4 * temperature + 1.28641212e-7 * temperature * temperature) / (1 + 8.42420235e-4 * temperature + 7.08145163e-7 * temperature * temperature)
    chroma_v = (0.317398726 + 4.22806245e-5 * temperature + 4.20481691e-8 * temperature * temperature) / (1 - 2.89741816e-5 * temperature + 1.61456053e-7 * temperature * temperature)
    x = 3 * chroma_u / (2 * chroma_u - 8 * chroma_v + 4)
    y = 2 * chroma_v / (2 * chroma_u - 8 * chroma_v + 4)
    big_x = x / y
    big_z = (1 - x - y) / y
    rgb = [3.2404542 * big_x - 1.5371385 - 0.4985314 * big_z,
           -0.9692660 * big_x + 1.8760108 + 0.0415560 * big_z,
           0.0556434 * big_x - 0.2040259 + 1.0572252 * big_z]
    rgb = [max(channel, 0.0) for channel in rgb]
    top = max(max(rgb), 1e-6)
    return [channel / top for channel in rgb]


def _srgb(channel):
    return 12.92 * channel if channel <= 0.0031308 else 1.055 * channel ** (1 / 2.4) - 0.055


def hex_color(kelvin):
    """«#ffb46b» — как этот свет выглядит на экране."""
    return "#" + "".join(f"{round(min(max(_srgb(channel), 0), 1) * 255):02x}" for channel in linear(kelvin))


def gradient(low, high, stops=12):
    """Полоса для стиля Qt: qlineargradient от low до high кельвинов."""
    parts = ", ".join(f"stop:{index / (stops - 1):.3f} {hex_color(low + (high - low) * index / (stops - 1))}" for index in range(stops))
    return f"qlineargradient(x1:0, y1:0, x2:1, y2:0, {parts})"
