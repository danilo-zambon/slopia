import argparse
import io
import json
import os
import random
import shutil
import subprocess
import sys
import time
import urllib.parse
from pathlib import Path
from typing import Optional

import requests
from PIL import Image

REPO_ROOT = Path(__file__).resolve().parents[2]
TOOL_ROOT = Path(__file__).resolve().parent
COMFY_DIR = TOOL_ROOT / "ComfyUI"
VENV_PYTHON = TOOL_ROOT / ".venv" / "Scripts" / "python.exe"
QUEUE_PATH = REPO_ROOT / "tools" / "vfx-pipeline" / "nano_banana_queue.json"
WALK_LAYOUT_TEMPLATE = REPO_ROOT / "data" / "sprites" / "summons" / "raw" / "summon_sh_divine_dog_black_walk_raw.jpg"

UNET_NAME = "qwen-image-edit-2511-Q4_K_M.gguf"
CLIP_NAME = "qwen_2.5_vl_7b_fp8_scaled.safetensors"
VAE_NAME = "qwen_image_vae.safetensors"
LORA_8STEP_NAME = "Qwen-Image-Edit-2511-Lightning-8steps-V1.0-bf16.safetensors"


def wait_for_comfy(base_url: str, timeout_sec: int = 120) -> bool:
    deadline = time.time() + timeout_sec
    while time.time() < deadline:
        try:
            r = requests.get(f"{base_url}/api/system_stats", timeout=3)
            if r.status_code == 200:
                return True
        except Exception:
            pass
        time.sleep(1.5)
    return False


def ensure_comfy_server(host: str, port: int) -> Optional[subprocess.Popen]:
    base_url = f"http://{host}:{port}"
    if wait_for_comfy(base_url, timeout_sec=3):
        print(f"[ComfyUI] Reusing running server at {base_url}", flush=True)
        return None

    print(f"[ComfyUI] Starting local server on {base_url}...", flush=True)
    log_path = TOOL_ROOT / "comfyui_server.log"
    log_file = open(log_path, "w", encoding="utf-8", errors="replace")
    cmd = [
        str(VENV_PYTHON),
        str(COMFY_DIR / "main.py"),
        "--listen", host,
        "--port", str(port),
        "--disable-auto-launch",
        "--reserve-vram", "4.0",
    ]
    proc = subprocess.Popen(
        cmd,
        cwd=str(COMFY_DIR),
        stdout=log_file,
        stderr=subprocess.STDOUT,
    )
    if not wait_for_comfy(base_url, timeout_sec=120):
        proc.terminate()
        raise RuntimeError(f"ComfyUI failed to start within 120s. Check {log_path}")
    print(f"[ComfyUI] Server ready at {base_url}", flush=True)
    return proc


def upload_reference_image(base_url: str, image_path: Path) -> str:
    with open(image_path, "rb") as f:
        files = {"image": (image_path.name, f, "image/jpeg")}
        data = {"overwrite": "true"}
        r = requests.post(f"{base_url}/api/upload/image", files=files, data=data, timeout=60)
        r.raise_for_status()
        payload = r.json()
        return payload["name"]


def build_qwen_edit_workflow(
    prompt: str,
    negative_prompt: str,
    seed: int,
    width: int = 1024,
    height: int = 1024,
    image1_name: Optional[str] = None,
    image2_name: Optional[str] = None,
    image3_name: Optional[str] = None,
    hq_mode: bool = False,
    steps_override: Optional[int] = None,
    cfg_override: Optional[float] = None,
    filename_prefix: str = "slopia_local",
) -> dict:
    """
    Official ComfyUI Qwen-Image-Edit-2511 graph with GGUF Q4_K_M + Lightning 8-steps LoRA.
    - Uses ModelSamplingAuraFlow(shift=3.1) + CFGNorm(strength=1.0)
    - Uses FluxKontextMultiReferenceLatentMethod(index_timestep_zero)
    - Supports 0, 1, 2, or 3 reference images via TextEncodeQwenImageEditPlus
    """
    steps = steps_override if steps_override is not None else (24 if hq_mode else 8)
    cfg = cfg_override if cfg_override is not None else (4.0 if hq_mode else 1.0)

    wf: dict = {
        "1": {
            "class_type": "UnetLoaderGGUF",
            "inputs": {"unet_name": UNET_NAME},
        },
        "2": {
            "class_type": "CLIPLoader",
            "inputs": {
                "clip_name": CLIP_NAME,
                "type": "qwen_image",
                "device": "default",
            },
        },
        "3": {
            "class_type": "VAELoader",
            "inputs": {"vae_name": VAE_NAME},
        },
        "4": {
            "class_type": "ModelSamplingAuraFlow",
            "inputs": {
                "model": ["1", 0],
                "shift": 3.1,
            },
        },
        "5": {
            "class_type": "CFGNorm",
            "inputs": {
                "model": ["4", 0],
                "strength": 1.0,
            },
        },
    }

    model_out = ["5", 0]
    if not hq_mode:
        wf["6"] = {
            "class_type": "LoraLoaderModelOnly",
            "inputs": {
                "model": ["5", 0],
                "lora_name": LORA_8STEP_NAME,
                "strength_model": 1.0,
            },
        }
        model_out = ["6", 0]

    pos_inputs: dict = {
        "clip": ["2", 0],
        "vae": ["3", 0],
        "prompt": prompt,
    }
    neg_inputs: dict = {
        "clip": ["2", 0],
        "vae": ["3", 0],
        "prompt": negative_prompt,
    }

    next_id = 20
    for idx, img_name in enumerate((image1_name, image2_name, image3_name), start=1):
        if img_name:
            load_id = str(next_id)
            scale_id = str(next_id + 1)
            next_id += 2
            wf[load_id] = {
                "class_type": "LoadImage",
                "inputs": {"image": img_name},
            }
            wf[scale_id] = {
                "class_type": "FluxKontextImageScale",
                "inputs": {"image": [load_id, 0]},
            }
            pos_inputs[f"image{idx}"] = [scale_id, 0]
            neg_inputs[f"image{idx}"] = [scale_id, 0]

    wf["10"] = {
        "class_type": "TextEncodeQwenImageEditPlus",
        "inputs": pos_inputs,
    }
    wf["11"] = {
        "class_type": "TextEncodeQwenImageEditPlus",
        "inputs": neg_inputs,
    }
    wf["12"] = {
        "class_type": "FluxKontextMultiReferenceLatentMethod",
        "inputs": {
            "conditioning": ["10", 0],
            "reference_latents_method": "index_timestep_zero",
        },
    }
    wf["13"] = {
        "class_type": "FluxKontextMultiReferenceLatentMethod",
        "inputs": {
            "conditioning": ["11", 0],
            "reference_latents_method": "index_timestep_zero",
        },
    }
    wf["14"] = {
        "class_type": "EmptySD3LatentImage",
        "inputs": {
            "width": width,
            "height": height,
            "batch_size": 1,
        },
    }
    wf["15"] = {
        "class_type": "KSampler",
        "inputs": {
            "model": model_out,
            "positive": ["12", 0],
            "negative": ["13", 0],
            "latent_image": ["14", 0],
            "seed": seed,
            "steps": steps,
            "cfg": cfg,
            "sampler_name": "euler",
            "scheduler": "simple",
            "denoise": 1.0,
        },
    }
    wf["16"] = {
        "class_type": "VAEDecode",
        "inputs": {
            "samples": ["15", 0],
            "vae": ["3", 0],
        },
    }
    wf["17"] = {
        "class_type": "SaveImage",
        "inputs": {
            "images": ["16", 0],
            "filename_prefix": filename_prefix,
        },
    }
    return wf


def run_workflow_and_fetch_image(base_url: str, workflow: dict, timeout_sec: int = 600) -> Image.Image:
    r = requests.post(f"{base_url}/api/prompt", json={"prompt": workflow}, timeout=60)
    if r.status_code != 200:
        raise RuntimeError(f"ComfyUI /api/prompt rejected ({r.status_code}): {r.text}")
    prompt_id = r.json()["prompt_id"]

    deadline = time.time() + timeout_sec
    while time.time() < deadline:
        hr = requests.get(f"{base_url}/api/history/{prompt_id}", timeout=30)
        hr.raise_for_status()
        hist = hr.json()
        if prompt_id in hist:
            entry = hist[prompt_id]
            status = entry.get("status", {})
            if status.get("status_str") == "error":
                raise RuntimeError(f"ComfyUI execution error: {json.dumps(status, indent=2)}")
            outputs = entry.get("outputs", {})
            for node_out in outputs.values():
                if "images" in node_out and node_out["images"]:
                    img_meta = node_out["images"][0]
                    qs = urllib.parse.urlencode({
                        "filename": img_meta["filename"],
                        "subfolder": img_meta.get("subfolder", ""),
                        "type": img_meta.get("type", "output"),
                    })
                    ir = requests.get(f"{base_url}/api/view?{qs}", timeout=60)
                    ir.raise_for_status()
                    return Image.open(io.BytesIO(ir.content)).convert("RGB")
        time.sleep(1.0)
    raise TimeoutError(f"Timed out waiting for prompt {prompt_id}")


WALK_QUADRANT_POSES = {
    "9001": (
        "TOP-LEFT frame 1: wolf mid-prowl stepping forward with front-right paw stretched far forward and hind-left paw lifting off the ground, tail streaming back; "
        "TOP-RIGHT frame 2: wolf gathering mid-run with body slightly lowered and front/back legs tucked close together under the chest; "
        "BOTTOM-LEFT frame 3: wolf pushing forward with opposite front-left paw extended far forward and back-right leg extended behind, head lunging forward; "
        "BOTTOM-RIGHT frame 4: wolf in full dynamic bounding leap stride with both front legs reaching forward and hind legs kicking far back, tail arched high."
    ),
    "9003": (
        "TOP-LEFT frame 1: winged owl shikigami flying with both bat wings raised high above its head and talons tucked; "
        "TOP-RIGHT frame 2: wings sweeping powerfully downward at horizontal mid-stroke with bright golden electric sparks; "
        "BOTTOM-LEFT frame 3: wings swept low beneath the body at bottom of flap, body lifted high, golden lightning crackling off feathers; "
        "BOTTOM-RIGHT frame 4: wings folding and pulling back upward on recovery stroke with glowing spark trail."
    ),
    "9005": (
        "TOP-LEFT frame 1: giant dark navy-blue toad crouched low and compressed on the ground preparing to jump; "
        "TOP-RIGHT frame 2: toad launching upward and forward with hind legs pushing off and front legs lifting; "
        "BOTTOM-LEFT frame 3: toad at high apex mid-air leap with hind legs stretched far backward and body angled forward; "
        "BOTTOM-RIGHT frame 4: toad descending and landing forward with front legs reaching down to absorb impact."
    ),
    "9006": (
        "TOP-LEFT frame 1: armored purple elephant marching with front-left leg raised high mid-stomp and trunk curled upward; "
        "TOP-RIGHT frame 2: front-left leg planted firmly while hind-right leg lifts forward and ears flare slightly; "
        "BOTTOM-LEFT frame 3: front-right heavy leg raised forward mid-stride with trunk swinging forward; "
        "BOTTOM-RIGHT frame 4: heavy full-weight stomp landing with all legs shifted in opposite stride and trunk swaying down."
    ),
    "9007": (
        "TOP-LEFT frame 1: white rabbit with crimson eyes crouched tightly coiled ready to spring; "
        "TOP-RIGHT frame 2: rabbit springing diagonally upward forward with hind legs extended straight back; "
        "BOTTOM-LEFT frame 3: rabbit curled mid-air at peak of hop with ears pinned back; "
        "BOTTOM-RIGHT frame 4: rabbit landing on front paws with hind legs tucking forward."
    ),
    "9008": (
        "TOP-LEFT frame 1: four-eyed stag with golden antlers trotting gracefully with front-right leg lifted high and bent; "
        "TOP-RIGHT frame 2: stag mid-glide with front legs crossing and hind-left leg pushing off; "
        "BOTTOM-LEFT frame 3: stag extending front-left leg far forward with head held proud; "
        "BOTTOM-RIGHT frame 4: stag in suspended graceful trot with legs gathered cleanly beneath body."
    ),
    "9009": (
        "TOP-LEFT frame 1: dark armored bull lowering horns forward into a charge with front-right hoof pawing high; "
        "TOP-RIGHT frame 2: bull galloping forward with body stretched and hind legs driving powerfully; "
        "BOTTOM-LEFT frame 3: bull mid-gallop with all four hooves gathered under chest in explosive momentum; "
        "BOTTOM-RIGHT frame 4: bull surging forward with front-left leg reaching out and horns thrust low."
    ),
    "9010": (
        "TOP-LEFT frame 1: dark purple-gold striped tiger stalking low with front-right paw reaching far forward; "
        "TOP-RIGHT frame 2: tiger coiling mid-stride with muscular shoulders hunched and tail whipping up; "
        "BOTTOM-LEFT frame 3: tiger lunging forward in a fierce pounce with front-left paw outstretched and claws bared; "
        "BOTTOM-RIGHT frame 4: tiger in full stretching sprint stride with hind legs kicking back."
    ),
    "9011": (
        "TOP-LEFT frame 1: Divine General Mahoraga striding menacingly forward with right leg stepping ahead, Sword of Extermination swung slightly back, golden wheel rotated; "
        "TOP-RIGHT frame 2: Mahoraga passing mid-stride with torso upright and arms swinging opposite; "
        "BOTTOM-LEFT frame 3: Mahoraga stepping forward powerfully with left leg ahead and Sword of Extermination raised forward; "
        "BOTTOM-RIGHT frame 4: Mahoraga leaning forward in heavy advancing march with golden dharma wheel turned a quarter notch."
    ),
    "9012": (
        "TOP-LEFT frame 1: spectral Rika Orimoto hovering high with flowing dark hair billowing left and clawed hands raised; "
        "TOP-RIGHT frame 2: Rika dipping slightly lower in a ghostly glide forward with violet-cyan aura flaring wider; "
        "BOTTOM-LEFT frame 3: Rika leaning menacingly forward with arms reaching out and hair whipping upward; "
        "BOTTOM-RIGHT frame 4: Rika rising smoothly back up in spectral float with trailing ethereal wisps."
    ),
    "9013": (
        "TOP-LEFT frame 1: Merged Beast Agito chimera striding forward with lightning wings raised high and right leg stepping ahead; "
        "TOP-RIGHT frame 2: Agito sweeping wings downward mid-stride with tail lashing and golden sparks; "
        "BOTTOM-LEFT frame 3: Agito lunging forward with left leg stepping ahead, claws forward, wings low; "
        "BOTTOM-RIGHT frame 4: Agito hovering/bounding upward with wings lifting back and electric aura flaring."
    ),
}


def build_walk_prompt(item: dict, use_layout_ref: bool = False) -> str:
    oid = str(item["outfitId"])
    desc = item["description"]
    quad_poses = WALK_QUADRANT_POSES.get(oid, desc)
    layout_clause = (
        "following the exact 2x2 quadrant layout, equal spacing, generous margins, and flat solid #00FF00 chroma-key green background of Picture 2. "
        if use_layout_ref
        else "arranged in an exact symmetrical 2x2 grid of 4 equal quadrants with generous empty green margin around the creature inside each quadrant. "
    )
    return (
        f"Transform the creature from Picture 1 into an animated 2x2 4-frame walk/movement cycle sprite sheet, "
        f"{layout_clause}"
        f"CRITICAL: DO NOT repeat the static pose from Picture 1! Each of the 4 quadrants MUST show a CLEARLY DIFFERENT, dynamic movement pose of the exact same creature from Picture 1 facing oblique 3/4 bottom-left: "
        f"{quad_poses} "
        f"Keep the exact design, colors, markings, sharp dark anime lineart, and HD 2D anime cel shading from Picture 1 while changing the legs, body posture, and tail dynamically in every quadrant. "
        f"100% flat pure solid bright green #00FF00 background with ZERO ground shadows, ZERO grid lines, ZERO borders, ZERO text, ZERO labels."
    )


def build_vfx_prompt(asset_id: str, description: str, key_mode: str, grid: str, style: str = "anime_hd") -> str:
    if grid == "1x1":
        layout = "Single centered full-frame 1x1 centerpiece illustration with generous margin from all edges."
    else:
        layout = (
            "Clean 2x2 grid 4-frame sequential animation sprite sheet (4 equal quadrants: "
            "top-left frame 1 ignition/startup, top-right frame 2 surge/expansion, "
            "bottom-left frame 3 peak impact/climax, bottom-right frame 4 dissipation/sparks). "
            "Leave generous empty margin inside each quadrant so no glow or particle touches or crosses quadrant boundaries."
        )

    if key_mode == "chroma_green":
        bg = "100% flat pure solid bright chroma-key green #00FF00 background with ZERO shadows, ZERO gradients, ZERO grid lines, ZERO borders."
    elif key_mode == "cosmic_backdrop":
        bg = "Circular cosmic/shadow domain floor backdrop centered in frame fading cleanly into pure solid black #000000 around the outer circular edge."
    else:
        bg = "100% pure solid pitch-black #000000 background designed for Additive Glow blending, with ZERO gray fog, ZERO grid lines, ZERO borders, ZERO floor."

    if style == "hd_pixelart":
        return (
            f"Crisp high-definition 16-bit / 32-bit HD Pixel Art combat VFX sprite sheet for a top-down 2D oblique RPG (Tibia / Octopath / Hyper Light Drifter / Blasphemous pixel art quality). "
            f"Effect: {description}. "
            f"{layout} "
            f"{bg} "
            f"Sharp visible square pixel clusters, hand-pixelated energy silhouettes, vibrant high-contrast pixel-art glow dithering, bold clean cores, NO smooth airbrushed gradients, NO photorealism, NO 3D render, "
            f"ZERO characters, ZERO people, ZERO hands/bodies (unless explicitly part of the spell effect), ZERO UI, ZERO text, ZERO watermarks."
        )

    return (
        f"High-definition 2D Japanese sakuga anime combat VFX sprite sheet for a 2D action RPG. "
        f"Effect: {description}. "
        f"{layout} "
        f"{bg} "
        f"Vibrant high-contrast anime energy rendering, razor-sharp cel-shaded cores, glowing additive bloom, dynamic motion streaks, "
        f"ZERO characters, ZERO people, ZERO hands/bodies (unless explicitly part of the spell effect), ZERO UI, ZERO text, ZERO watermarks."
    )


def build_archon_creature_prompt(creature: dict) -> str:
    cid = creature["id"].replace("_", " ")
    ability = creature.get("ability", "")
    c1 = creature.get("primaryColorHex", "#FACC15")
    c2 = creature.get("secondaryColorHex", "#6366F1")
    return (
        f"Single centered full-frame 1x1 high-definition 32-bit HD Pixel Art RPG boss creature sprite in classic 2D oblique 3/4 top-down perspective (facing bottom-left, Tibia / Ragnarok / Octopath boss pixel art quality). "
        f"Creature: colossal mythic divine entity '{cid}' (primary color {c1}, secondary color {c2}, signature power theme: {ability}). "
        f"Sharp visible pixel art clusters, crisp dark pixel outlines, dramatic high-contrast shading, generous empty green margin around the creature. "
        f"100% flat pure solid bright chroma-key green #00FF00 background with ZERO ground shadows, ZERO floor tiles, ZERO borders, ZERO text, ZERO labels."
    )


WAVE2_VFX_DESCRIPTIONS = {
    "vfx_yuta_domain_katanas": ("1x1", "chroma_green", "Domain Expansion True Mutual Love circular battlefield floor packed with dozens of gleaming anime katanas planted upright into dark stone ground with pale violet-cyan cursed mist and crimson knot ribbons"),
    "vfx_geto_curse_orb": ("2x2", "additive_black", "Cursed Spirit Manipulation swirling dark obsidian-indigo and violet-magenta cursed spirit compression orb condensing into a glossy glowing black-purple sphere with eerie spirit wisps"),
    "vfx_geto_centipede_swarm": ("2x2", "additive_black", "Swarm of glowing spectral dark-violet and neon-crimson cursed centipedes surging forward in an anime energy wave with sharp venomous trails"),
    "vfx_geto_curse_portal": ("2x2", "additive_black", "Dark jagged dimensional cursed spirit summoning portal vortex glowing deep purple, indigo, and eerie magenta with swirling spirit tendrils emerging"),
    "vfx_megumi_shadow_garden": ("1x1", "cosmic_backdrop", "Chimera Shadow Garden circular pooling liquid abyssal black-indigo shadow domain floor with shimmering dark-cyan ripples, skeletal spine shadows and swirling cursed ink"),
    "vfx_yuta_rika_aura": ("2x2", "additive_black", "Overwhelming Queen of Curses pure radiant cyan-white and pale-violet billowing cursed energy aura flames rising in fierce anime sakuga waves"),
    "vfx_yuta_cursed_speech": ("2x2", "additive_black", "Cursed Speech megaphone sonic shockwave cone of concentric glowing violet-cyan soundwave rings and arcane snake-fang rune ripples blasting forward"),
    "vfx_yuta_katana_arc": ("2x2", "additive_black", "Blazing high-speed anime katana crescent slash arc infused with dense bright cyan-white and violet cursed energy trails and spark bursts"),
    "vfx_kurapika_chain_jail": ("2x2", "additive_black", "Conjured gleaming silver-gold metallic anime judgment chains coiling and snapping tight around a center point with intense golden-scarlet aura sparks"),
    "vfx_kurapika_holy_chain": ("2x2", "additive_black", "Holy Chain radiant cross-tipped golden-emerald healing chain swirling upward with luminous restorative light motes and warm emerald-gold sparkles"),
    "vfx_kurapika_judgment_chain": ("2x2", "additive_black", "Judgment Chain razor-sharp dagger-tipped crimson-gold Nen chain piercing straight forward with glowing scarlet aura rings and sinister lock seal"),
    "vfx_netero_clap_wave": ("2x2", "additive_black", "100-Type Guanyin Bodhisattva colossal golden praying-hands shockwave blast erupting outward in blinding gold-white sonic pressure rings and speed lines"),
    "vfx_netero_99_barrage": ("2x2", "additive_black", "Ninety-Ninth Hand blinding flurry of multiple glowing golden spectral Buddha palm strike afterimages hammering forward with incandescent gold impact bursts"),
    "vfx_netero_zero_hand": ("2x2", "additive_black", "Zero Hand cataclysmic pure white-gold solar annihilation laser beam torrent roaring horizontally with blinding golden flare rings and incinerating aura"),
    "vfx_zagred_storm_blades": ("2x2", "additive_black", "Word Soul Magic barrage of jagged pitch-violet and pale-lilac demonic broadswords and spears raining down diagonally with dark-magenta impact flashes"),
    "vfx_zagred_word_reflect": ("2x2", "additive_black", "Word Soul Magic crimson-violet arcane mirror barrier shield shattering and repelling incoming energy outward in sharp geometric prism shockwaves"),
}


def find_base_summon_raw(walk_raw_rel: str) -> Optional[Path]:
    base_rel = walk_raw_rel.replace("_walk_raw.jpg", "_raw.jpg")
    p = REPO_ROOT / base_rel
    return p if p.exists() else None


def quantize_tibia_pixel_art(img: Image.Image, target_px: int) -> Image.Image:
    """Optional crisp downscale + limited palette helper for Tibia-style pixel art sprites."""
    small = img.resize((target_px, target_px), Image.Resampling.NEAREST)
    quant = small.convert("P", palette=Image.Palette.ADAPTIVE, colors=32).convert("RGB")
    return quant


def main() -> int:
    parser = argparse.ArgumentParser(description="Slopia local Qwen-Image-Edit-2511 generator via ComfyUI")
    parser.add_argument("--host", default="127.0.0.1")
    parser.add_argument("--port", type=int, default=8188)
    parser.add_argument("--category", choices=["walk", "summon_vfx", "wave2_vfx", "porao_vfx", "archon_vfx", "archon_creatures", "custom"], required=True)
    parser.add_argument("--only", nargs="*", help="Filter specific outfitIds (e.g. 9001 9003) or assetIds")
    parser.add_argument("--skip-existing", action="store_true", help="Skip items whose output raw file already exists")
    parser.add_argument("--limit", type=int, default=0, help="Max items to generate in this run (0 = all)")
    parser.add_argument("--seed", type=int, default=0, help="Fixed seed (0 = random)")
    parser.add_argument("--hq", action="store_true", help="Disable 8-step Lightning LoRA and run 24 steps CFG 4.0")
    parser.add_argument("--steps", type=int, default=None)
    parser.add_argument("--cfg", type=float, default=None)
    parser.add_argument("--prompt", default="", help="Custom prompt (for --category custom)")
    parser.add_argument("--ref1", default="", help="Optional reference image 1 (for --category custom)")
    parser.add_argument("--ref2", default="", help="Optional reference image 2 (for --category custom)")
    parser.add_argument("--out", default="", help="Output path (for --category custom)")
    parser.add_argument("--tibia-px", type=int, default=0, help="Optional pixel-art quantize size (e.g. 32 or 64)")
    parser.add_argument("--neg", default="", help="Override negative prompt")
    parser.add_argument("--use-layout-ref", action="store_true", help="Pass a second layout template image for walk sheets")
    parser.add_argument("--keep-server", action="store_true", help="Do not stop ComfyUI if started by this script")
    args = parser.parse_args()

    base_url = f"http://{args.host}:{args.port}"
    proc = ensure_comfy_server(args.host, args.port)
    neg = args.neg or "nsfw, nude, explicit, sexualized, suggestive, lewd, blurry, low quality, text, watermark, signature, grid lines, black border, frame lines, split line, cropped edge, shadows on green screen, gradient background, 3d render, photorealistic"

    try:
        if args.category == "custom":
            if not args.prompt or not args.out:
                raise ValueError("--prompt and --out are required for --category custom")
            seed = args.seed or random.randint(1, 2**31 - 1)
            t0 = time.time()
            img1 = upload_reference_image(base_url, Path(args.ref1)) if args.ref1 else None
            img2 = upload_reference_image(base_url, Path(args.ref2)) if args.ref2 else None
            wf = build_qwen_edit_workflow(
                prompt=args.prompt,
                negative_prompt=neg,
                seed=seed,
                image1_name=img1,
                image2_name=img2,
                hq_mode=args.hq,
                steps_override=args.steps,
                cfg_override=args.cfg,
                filename_prefix="slopia_custom",
            )
            img = run_workflow_and_fetch_image(base_url, wf)
            out_path = Path(args.out)
            out_path.parent.mkdir(parents=True, exist_ok=True)
            img.save(out_path, quality=95)
            if args.tibia_px > 0:
                px_img = quantize_tibia_pixel_art(img, args.tibia_px)
                px_out = out_path.with_name(f"{out_path.stem}_{args.tibia_px}px.png")
                px_img.save(px_out)
            print(f"[OK] Custom saved -> {out_path} ({time.time() - t0:.1f}s, seed={seed})", flush=True)
            return 0

        queue = json.loads(QUEUE_PATH.read_text(encoding="utf-8"))
        only_set = set(args.only) if args.only else None
        done = 0

        if args.category == "walk":
            layout_ref_name = upload_reference_image(base_url, WALK_LAYOUT_TEMPLATE) if args.use_layout_ref else None
            for item in queue.get("summonWalkAnimations", []):
                oid = str(item["outfitId"])
                if only_set and oid not in only_set:
                    continue
                base_raw = find_base_summon_raw(item["rawFile"])
                if not base_raw:
                    print(f"[WARN] Missing base raw for outfit {oid}, skipping", flush=True)
                    continue
                img1_name = upload_reference_image(base_url, base_raw)
                seed = args.seed or random.randint(1, 2**31 - 1)
                prompt = build_walk_prompt(item, use_layout_ref=args.use_layout_ref)
                t0 = time.time()
                print(f"[GEN WALK] outfit_{oid} (seed={seed}, hq={args.hq})...", flush=True)
                wf = build_qwen_edit_workflow(
                    prompt=prompt,
                    negative_prompt=neg,
                    seed=seed,
                    image1_name=img1_name,
                    image2_name=layout_ref_name,
                    hq_mode=args.hq,
                    steps_override=args.steps,
                    cfg_override=args.cfg,
                    filename_prefix=f"walk_{oid}",
                )
                img = run_workflow_and_fetch_image(base_url, wf)
                out_path = REPO_ROOT / item["rawFile"]
                out_path.parent.mkdir(parents=True, exist_ok=True)
                img.save(out_path, format="JPEG", quality=95)
                print(f"[OK] Saved {out_path} ({time.time() - t0:.1f}s)", flush=True)
                done += 1
                if args.limit and done >= args.limit:
                    break

        elif args.category == "archon_creatures":
            creatures_path = REPO_ROOT / "data" / "balance" / "archon_creation_creatures.json"
            creatures = json.loads(creatures_path.read_text(encoding="utf-8"))
            for c in creatures:
                oid = str(c["outfitId"])
                if only_set and oid not in only_set and c["id"] not in only_set:
                    continue
                out_path = REPO_ROOT / "data" / "sprites" / "summons" / "raw" / f"archon_creature_{oid}_raw.jpg"
                if args.skip_existing and out_path.exists():
                    print(f"[SKIP] {out_path.name} already exists", flush=True)
                    continue
                seed = args.seed or random.randint(1, 2**31 - 1)
                prompt = build_archon_creature_prompt(c)
                t0 = time.time()
                print(f"[GEN ARCHON CREATURE] outfit_{oid} ({c['id']}, seed={seed})...", flush=True)
                wf = build_qwen_edit_workflow(
                    prompt=prompt,
                    negative_prompt=neg,
                    seed=seed,
                    hq_mode=args.hq,
                    steps_override=args.steps,
                    cfg_override=args.cfg,
                    filename_prefix=f"archon_creature_{oid}",
                )
                img = run_workflow_and_fetch_image(base_url, wf)
                out_path.parent.mkdir(parents=True, exist_ok=True)
                img.save(out_path, format="JPEG", quality=95)
                print(f"[OK] Saved {out_path} ({time.time() - t0:.1f}s)", flush=True)
                done += 1
                if args.limit and done >= args.limit:
                    break

        else:
            if args.category == "summon_vfx":
                items = [
                    (x["assetId"], x["grid"], x["keyMode"], x["description"], x.get("style", "anime_hd"))
                    for x in queue.get("summonAttackVfxSheets", [])
                ]
            elif args.category == "porao_vfx":
                items = [
                    (x["assetId"], x["grid"], x["keyMode"], x["description"], x.get("style", "anime_hd"))
                    for x in queue.get("poraoIsaacVfxSheets", [])
                ]
            elif args.category == "archon_vfx":
                items = [
                    (x["assetId"], x["grid"], x["keyMode"], x["description"], x.get("style", "hd_pixelart"))
                    for x in queue.get("archonOriginVfxSheets", [])
                ]
            else:
                items = []
                for aid in queue.get("vfxSheets", []):
                    grid, key_mode, desc = WAVE2_VFX_DESCRIPTIONS.get(
                        aid, ("2x2", "additive_black", aid.replace("_", " "))
                    )
                    items.append((aid, grid, key_mode, desc, "anime_hd"))

            for asset_id, grid, key_mode, desc, style in items:
                if only_set and asset_id not in only_set:
                    continue
                out_path = REPO_ROOT / "data" / "sprites" / "vfx" / "raw" / f"{asset_id}_raw.jpg"
                if args.skip_existing and out_path.exists():
                    print(f"[SKIP] {out_path.name} already exists", flush=True)
                    continue
                seed = args.seed or random.randint(1, 2**31 - 1)
                prompt = build_vfx_prompt(asset_id, desc, key_mode, grid, style=style)
                t0 = time.time()
                print(f"[GEN VFX] {asset_id} ({grid}, {key_mode}, {style}, seed={seed}, hq={args.hq})...", flush=True)
                wf = build_qwen_edit_workflow(
                    prompt=prompt,
                    negative_prompt=neg,
                    seed=seed,
                    hq_mode=args.hq,
                    steps_override=args.steps,
                    cfg_override=args.cfg,
                    filename_prefix=asset_id,
                )
                img = run_workflow_and_fetch_image(base_url, wf)
                out_path.parent.mkdir(parents=True, exist_ok=True)
                img.save(out_path, format="JPEG", quality=95)
                print(f"[OK] Saved {out_path} ({time.time() - t0:.1f}s)", flush=True)
                done += 1
                if args.limit and done >= args.limit:
                    break

        print(f"=== GENERATION FINISHED: {done} item(s) ===", flush=True)
        return 0
    finally:
        if proc is not None and not args.keep_server:
            print("[ComfyUI] Stopping temporary server...", flush=True)
            proc.terminate()
            try:
                proc.wait(timeout=15)
            except subprocess.TimeoutExpired:
                proc.kill()


if __name__ == "__main__":
    sys.exit(main())
