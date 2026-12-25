import os
import shutil
import subprocess
import sys
import tempfile
import wave

import torch
from demucs.apply import apply_model
from demucs.pretrained import get_model
from demucs.separate import load_track, save_audio


STEMS = ("drums", "bass", "other", "vocals", "guitar", "piano")
CHUNK_SECONDS = 300
MAX_CHUNKS = 24


def _append_stems(chunk_path, demucs_root, output_root, model_name, writers, parameters):
    chunk_name = os.path.splitext(os.path.basename(chunk_path))[0]
    result_folder = os.path.join(demucs_root, model_name, chunk_name)
    if not os.path.isdir(result_folder):
        raise RuntimeError(f"Demucs did not create its expected output: {result_folder}")

    readers = []
    try:
        for stem in STEMS:
            stem_path = os.path.join(result_folder, f"{stem}.wav")
            if not os.path.isfile(stem_path):
                raise RuntimeError(f"Demucs did not generate the {stem} stem for {chunk_name}.")
            reader = wave.open(stem_path, "rb")
            if reader.getnchannels() != 2 or reader.getsampwidth() != 2 or reader.getframerate() != 44100:
                reader.close()
                raise RuntimeError(f"Demucs generated an unsupported WAV format for {stem}.")
            chunk_parameters = reader.getparams()
            if parameters[0] is None:
                parameters[0] = chunk_parameters[:3]
            elif parameters[0] != chunk_parameters[:3]:
                reader.close()
                raise RuntimeError("Demucs generated incompatible stem formats between chunks.")
            if writers[stem] is None:
                output_path = os.path.join(output_root, f"{stem}.wav")
                writers[stem] = wave.open(output_path, "wb")
                writers[stem].setparams((chunk_parameters.nchannels, chunk_parameters.sampwidth,
                                         chunk_parameters.framerate, 0, "NONE", "not compressed"))
            readers.append((stem, reader))

        for stem, reader in readers:
            while True:
                frames = reader.readframes(65536)
                if not frames:
                    break
                writers[stem].writeframesraw(frames)
    finally:
        for _, reader in readers:
            reader.close()
    shutil.rmtree(os.path.join(demucs_root, model_name, chunk_name), ignore_errors=True)


def run(input_path, output_path):
    if not os.path.isfile(input_path):
        raise FileNotFoundError(f"Audio input not found: {input_path}")

    ffmpeg = shutil.which("ffmpeg")
    if ffmpeg is None:
        raise RuntimeError("FFmpeg is required to split long audio into processable chunks.")

    os.makedirs(output_path, exist_ok=True)
    temporary_root = tempfile.mkdtemp(prefix="audio-separator-")
    chunks_root = os.path.join(temporary_root, "chunks")
    demucs_root = os.path.join(temporary_root, "stems")
    os.makedirs(chunks_root)
    os.makedirs(demucs_root)
    writers = {stem: None for stem in STEMS}
    parameters = [None]
    try:
        pattern = os.path.join(chunks_root, "chunk-%04d.wav")
        subprocess.run([
            ffmpeg, "-hide_banner", "-loglevel", "error", "-y", "-i", input_path,
            "-vn", "-ac", "2", "-ar", "44100", "-c:a", "pcm_s16le",
            "-f", "segment", "-segment_format", "wav", "-segment_time", str(CHUNK_SECONDS),
            "-reset_timestamps", "1", pattern
        ], check=True, stdout=subprocess.DEVNULL, stderr=subprocess.PIPE, text=True)
        chunks = sorted(
            os.path.join(chunks_root, name)
            for name in os.listdir(chunks_root)
            if name.lower().endswith(".wav")
        )
        if not chunks:
            raise RuntimeError("FFmpeg did not produce audio chunks.")
        if len(chunks) > MAX_CHUNKS:
            raise RuntimeError("Audio separation is limited to 2 hours.")

        model_name = "htdemucs_6s"
        device = "cuda" if torch.cuda.is_available() else "cpu"
        fast_mode = os.environ.get("AUDIO_SEPARATOR_FAST", "1") == "1"
        if device == "cpu":
            torch.set_num_threads(min(os.cpu_count() or 1, 8))
        model = get_model(model_name)
        model.eval()
        for chunk_path in chunks:
            mix = load_track(chunk_path, model.audio_channels, model.samplerate)
            reference = mix.mean(0)
            mix -= reference.mean()
            mix /= reference.std()
            sources = apply_model(
                model,
                mix[None],
                device=device,
                shifts=0 if fast_mode else 1,
                split=True,
                overlap=0.1 if fast_mode else 0.25,
                progress=True,
                num_workers=0,
            )[0]
            sources *= reference.std()
            sources += reference.mean()
            result_folder = os.path.join(demucs_root, model_name, os.path.splitext(os.path.basename(chunk_path))[0])
            os.makedirs(result_folder, exist_ok=True)
            for source, stem in zip(sources, model.sources):
                save_audio(source, os.path.join(result_folder, f"{stem}.wav"),
                           samplerate=model.samplerate, bitrate=320, preset=2,
                           clip="rescale", as_float=False, bits_per_sample=16)
            _append_stems(chunk_path, demucs_root, output_path, model_name, writers, parameters)
            os.remove(chunk_path)

        for stem, writer in writers.items():
            if writer is None:
                raise RuntimeError(f"Demucs did not generate the {stem} stem.")
            writer.close()
            writers[stem] = None
    except subprocess.CalledProcessError as error:
        details = error.stderr.strip() if error.stderr else str(error)
        raise RuntimeError(f"Could not prepare audio chunks: {details}") from error
    finally:
        for stem, writer in writers.items():
            if writer is not None:
                writer.close()
        shutil.rmtree(temporary_root, ignore_errors=True)

    if any(not os.path.isfile(os.path.join(output_path, f"{stem}.wav")) for stem in STEMS):
        raise RuntimeError("Demucs did not generate all six audio stems.")


if __name__ == "__main__":
    if len(sys.argv) != 3:
        raise SystemExit("Usage: separate.py <input-audio> <output-directory>")
    run(sys.argv[1], sys.argv[2])
