import os
import shutil
import sys
from pathlib import Path
from huggingface_hub import hf_hub_download

ROOT = Path(__file__).resolve().parent
MODELS_DIR = ROOT / "ComfyUI" / "models"

DOWNLOADS = [
    (
        "Comfy-Org/Qwen-Image_ComfyUI",
        "split_files/vae/qwen_image_vae.safetensors",
        MODELS_DIR / "vae" / "qwen_image_vae.safetensors",
    ),
    (
        "lightx2v/Qwen-Image-Edit-2511-Lightning",
        "Qwen-Image-Edit-2511-Lightning-8steps-V1.0-bf16.safetensors",
        MODELS_DIR / "loras" / "Qwen-Image-Edit-2511-Lightning-8steps-V1.0-bf16.safetensors",
    ),
    (
        "Comfy-Org/Qwen-Image_ComfyUI",
        "split_files/text_encoders/qwen_2.5_vl_7b_fp8_scaled.safetensors",
        MODELS_DIR / "text_encoders" / "qwen_2.5_vl_7b_fp8_scaled.safetensors",
    ),
    (
        "unsloth/Qwen-Image-Edit-2511-GGUF",
        "qwen-image-edit-2511-Q4_K_M.gguf",
        MODELS_DIR / "diffusion_models" / "qwen-image-edit-2511-Q4_K_M.gguf",
    ),
]


def main() -> int:
    os.environ["HF_HUB_DISABLE_SYMLINKS_WARNING"] = "1"
    tmp_dir = ROOT / ".hf_dl_tmp"
    tmp_dir.mkdir(parents=True, exist_ok=True)

    # Remove partial curl file if tiny/corrupt
    vae_dst = MODELS_DIR / "vae" / "qwen_image_vae.safetensors"
    if vae_dst.exists() and vae_dst.stat().st_size < 200_000_000:
        vae_dst.unlink()

    for repo_id, filename, dst in DOWNLOADS:
        dst.parent.mkdir(parents=True, exist_ok=True)
        if dst.exists() and dst.stat().st_size > 100_000_000:
            gb = dst.stat().st_size / (1024 ** 3)
            print(f"[SKIP] Already present: {dst.name} ({gb:.2f} GB)", flush=True)
            continue

        print(f"[DL] {repo_id} :: {filename}", flush=True)
        downloaded = hf_hub_download(
            repo_id=repo_id,
            filename=filename,
            local_dir=str(tmp_dir),
        )
        src_path = Path(downloaded)
        if dst.exists():
            dst.unlink()
        shutil.move(str(src_path), str(dst))
        gb = dst.stat().st_size / (1024 ** 3)
        print(f"[OK] Saved -> {dst} ({gb:.2f} GB)", flush=True)

    # Clean up temporary HF download metadata to keep disk clean
    shutil.rmtree(tmp_dir, ignore_errors=True)
    free_gb = shutil.disk_usage(str(ROOT)).free / (1024 ** 3)
    print(f"=== ALL MODELS READY | Free disk: {free_gb:.1f} GB ===", flush=True)
    return 0


if __name__ == "__main__":
    sys.exit(main())
