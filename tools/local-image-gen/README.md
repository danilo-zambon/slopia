# Slopia — Gerador Local Offline de Sprites & VFX 2D HD (Zero Tokens)

Substituto local 100% gratuito e ilimitado do Nano Banana rodando na **NVIDIA RTX 5060 Ti (16 GB VRAM, Blackwell `sm_120`)** com **ComfyUI + PyTorch `2.14.1+cu130` (`comfy_kitchen` CUDA nativo) + Qwen-Image-Edit-2511 (`Q4_K_M` GGUF) + Lightning 8-steps LoRA**.

## Stack Instalada (gitignored em `tools/local-image-gen/`)
- **Runtime:** `tools/local-image-gen/.venv` (Python 3.11 + PyTorch `2.14.1+cu130`) + `ComfyUI` + `ComfyUI-GGUF`
- **Diffusion Model:** `qwen-image-edit-2511-Q4_K_M.gguf` (11,96 GB — cabe inteiro nos 16 GB de VRAM)
- **Text Encoder:** `qwen_2.5_vl_7b_fp8_scaled.safetensors` (8,74 GB)
- **VAE:** `qwen_image_vae.safetensors` (0,24 GB)
- **LoRA Rápida Alta Nitidez:** `Qwen-Image-Edit-2511-Lightning-8steps-V1.0-bf16.safetensors` (0,79 GB)

## Comandos Prontos

```powershell
# 1) Gerar animacoes de andar 2x2 pendentes da fila (mantendo identidade exata da sprite base)
tools\local-image-gen\.venv\Scripts\python.exe tools\local-image-gen\generate_slopia_local.py --category walk
powershell -ExecutionPolicy Bypass -File tools/vfx-pipeline/generate_summon_sprites.ps1

# 2) Gerar VFX de ataque das invocacoes (10 Sombras + Rika)
tools\local-image-gen\.venv\Scripts\python.exe tools\local-image-gen\generate_slopia_local.py --category summon_vfx

# 3) Gerar VFX restantes da Onda 2
tools\local-image-gen\.venv\Scripts\python.exe tools\local-image-gen\generate_slopia_local.py --category wave2_vfx

# 4) Gerar VFX do Porao / Isaac
tools\local-image-gen\.venv\Scripts\python.exe tools\local-image-gen\generate_slopia_local.py --category porao_vfx

# 5) Processar todas as folhas VFX geradas para RGBA 32-bit + vfx_manifest.json
powershell -ExecutionPolicy Bypass -File tools/vfx-pipeline/process_vfx_sheets.ps1 -ArtifactDir "data/sprites/vfx/_none"

# 6) Gerar sprite customizada (anime ou pixel art estilo Tibia com referencia + quantizacao opcional)
tools\local-image-gen\.venv\Scripts\python.exe tools\local-image-gen\generate_slopia_local.py `
  --category custom `
  --ref1 "data/sprites/summons/raw/summon_sh_nue_raw.jpg" `
  --prompt "Classic 2D oblique 45-degree Tibia-style pixel art RPG sprite..." `
  --out "tools/local-image-gen/output/custom_test.jpg" `
  --tibia-px 64
```

### Dicas de Velocidade e Qualidade
- **GPU livre (sem jogos abertos em paralelo):** cada folha VFX `1024×1024` leva **~45–65s** e cada folha de andar com referência leva **~75–95s** (8 steps Lightning).
- **Modo Ultra-HQ (`--hq`):** desativa a Lightning LoRA e roda **24 steps / CFG 4.0** quando quiser nitidez máxima em uma arte centerpiece específica.
- **Re-gerar apenas itens específicos:** use `--only 9003 9005` ou `--only vfx_yuta_domain_katanas --seed 12345`.
