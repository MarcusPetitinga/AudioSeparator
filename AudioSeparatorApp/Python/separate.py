import os
import shutil
import sys

import torch
from demucs.separate import main


def run(input_path, output_path):
    if not os.path.isfile(input_path):
        raise FileNotFoundError(f"Audio input not found: {input_path}")

    os.makedirs(output_path, exist_ok=True)
    model_name = "htdemucs_6s"
    previous_argv = sys.argv
    try:
        sys.argv = ["demucs", "--device", "cpu", "-n", model_name, "-o", output_path, input_path]
        main()
    finally:
        sys.argv = previous_argv

    input_name = os.path.splitext(os.path.basename(input_path))[0]
    result_folder = os.path.join(output_path, model_name, input_name)
    if not os.path.isdir(result_folder):
        raise RuntimeError(f"Demucs did not create its expected output: {result_folder}")

    for file_name in os.listdir(result_folder):
        if file_name.lower().endswith(".wav"):
            shutil.move(os.path.join(result_folder, file_name), os.path.join(output_path, file_name))

    shutil.rmtree(os.path.join(output_path, model_name), ignore_errors=True)
    if len([name for name in os.listdir(output_path) if name.lower().endswith(".wav")]) != 6:
        raise RuntimeError("Demucs did not generate all six audio stems.")


if __name__ == "__main__":
    if len(sys.argv) != 3:
        raise SystemExit("Usage: separate.py <input-audio> <output-directory>")
    run(sys.argv[1], sys.argv[2])
