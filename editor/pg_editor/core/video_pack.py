"""Ролики — в кадры при сборке игры (её решение 11.12, вариант 1: ffmpeg в игре не нужен ни на какой системе).

Сборка берёт каждый видеофайл проекта и кладёт в игру вместо него «ролик.mp4.pgvideo» (кадры JPEG нужного размера) и
«ролик.mp4.ogg» (звук, если есть). Движок читает их сам (engine/src/PG.Rendering/Assets/VideoFrames.cs). ffmpeg нужен
только у того, кто собирает игру, как инструмент: в игру он не попадает, и его лицензия на игру не переходит.
Переведённое помнится в кэше по содержимому файла: вторая сборка с тем же роликом его не переводит.

Формат .pgvideo: «PGV1», ширина, высота (int32), кадров в секунду (float32), число кадров (int32), начала кадров и конец
последнего (int64, от начала файла), потом JPEG подряд. Числа — little-endian."""
import hashlib
import json
import shutil
import struct
import subprocess
import tempfile
from pathlib import Path

SUFFIXES = (".mp4", ".webm", ".mkv", ".mov", ".avi", ".ogv", ".m4v")
# как в движке: шире 1280 не нужно; JPEG -q 4 — почти без потерь на глаз
WIDEST = 1280
FASTEST = 30
QUALITY = 4
VERSION = 1                                     # поменялся способ перевода — кэш не годится


def is_video(path):
    return Path(path).suffix.lower() in SUFFIXES


def tool(name):
    """ffmpeg / ffprobe у того, кто собирает игру; None — нет."""
    return shutil.which(name)


def size(width, height):
    """Размер кадров — как в движке (VideoStream.Open)."""
    if width > WIDEST:
        height, width = max(2, round(height * WIDEST / width / 2) * 2), WIDEST
    return width, height


def probe(path, ffprobe):
    run = subprocess.run([ffprobe, "-v", "error", "-select_streams", "v:0", "-show_entries", "stream=width,height,r_frame_rate", "-of", "json", str(path)],
                         capture_output=True, text=True, timeout=60)
    stream = (json.loads(run.stdout or "{}").get("streams") or [{}])[0]
    top, _, bottom = stream.get("r_frame_rate", "30/1").partition("/")
    rate = float(top) / float(bottom or 1) if float(bottom or 1) else 30.0
    if not stream.get("width"):
        raise ValueError("build.video_unreadable")
    return int(stream["width"]), int(stream["height"]), min(max(rate, 1.0), FASTEST)


def pack(source, cache):
    """Перевести ролик; (путь .pgvideo, путь .ogg или None). Готовое из кэша — сразу."""
    ffmpeg = tool("ffmpeg")
    ffprobe = tool("ffprobe")
    if not ffmpeg or not ffprobe:
        raise ValueError("build.video_no_ffmpeg")
    digest = hashlib.sha1(Path(source).read_bytes() + f"|{VERSION}|{WIDEST}|{FASTEST}|{QUALITY}".encode()).hexdigest()
    done = Path(cache) / f"{digest}.pgvideo"
    sound = Path(cache) / f"{digest}.ogg"
    if done.exists():
        return done, sound if sound.exists() else None
    Path(cache).mkdir(parents=True, exist_ok=True)
    width, height, rate = probe(source, ffprobe)
    width, height = size(width, height)
    with tempfile.TemporaryDirectory() as work:
        subprocess.run([ffmpeg, "-v", "error", "-nostdin", "-y", "-i", str(source), "-an", "-vf", f"scale={width}:{height},fps={rate:g}",
                        "-q:v", str(QUALITY), "-f", "image2", f"{work}/%06d.jpg"], check=True, capture_output=True, timeout=3600)
        frames = sorted(Path(work).glob("*.jpg"))
        if not frames:
            raise ValueError("build.video_unreadable")
        done.write_bytes(_file(width, height, rate, [frame.read_bytes() for frame in frames]))
    audio = subprocess.run([ffmpeg, "-v", "error", "-nostdin", "-y", "-i", str(source), "-vn", "-c:a", "libvorbis", "-q:a", "4", str(sound)],
                           capture_output=True, timeout=3600)
    if audio.returncode != 0:                   # в ролике нет звука — и не надо
        sound.unlink(missing_ok=True)
    return done, sound if sound.exists() else None


def _file(width, height, rate, frames):
    head = 20 + (len(frames) + 1) * 8
    starts = []
    at = head
    for frame in frames:
        starts.append(at)
        at += len(frame)
    starts.append(at)
    return b"PGV1" + struct.pack("<iifi", width, height, rate, len(frames)) + struct.pack(f"<{len(starts)}q", *starts) + b"".join(frames)


def convert(files, cache):
    """Файлы игры [(имя в игре, путь)]: ролики заменены на .pgvideo и .ogg, остальное как было."""
    result = []
    for name, path in files:
        if not is_video(path):
            result.append((name, path))
            continue
        frames, sound = pack(path, cache)
        result.append((name + ".pgvideo", frames))
        if sound:
            result.append((name + ".ogg", sound))
    return result
