# 02 — Stack Tecnológica

> **Última atualização:** 2026-12-23

| Camada | Tecnologia | Observações |
| :--- | :--- | :--- |
| **Runtime & Linguagem** | **C# / .NET 10** (`net10.0`, `TreatWarningsAsErrors=true`) | SDK `10.0.405` validado em Windows e Linux. |
| **Rede** | **TCP (`Socket` / `TcpListener` com `NoDelay = true`)** + Codec Binário `Span<byte>` | Ordem garantida para passos em grid, *target lock* e exaustão estilo Tibia. |
| **Cliente Gráfico 2D** | **`MonoGame.Framework.DesktopGL` `3.8.6.1`** | Sem `SadConsole`. 60 FPS GPU direto. |
| **Sprites de Mundo / Entidades / Itens** | **`OtspSpritePack` (`PixelArt/` + `data/sprites/`)** | Terrenos, paredes, telhados, props, itens, outfits/Paperdoll, NPCs e monstros. |
| **Geração de Sprites & Efeitos Visuais (VFX)** | **Gerador Local Offline padrão (`tools/local-image-gen/generate_slopia_local.py` — ComfyUI + Qwen-Image-Edit-2511 Q4_K_M + Lightning 8-steps LoRA em GPU local) -> Sprite Sheets 2D HD / HD Pixel Art (`data/sprites/vfx/`, `data/sprites/summons/`) + `CinematicAnimeVfxRenderer` (Additive Glow, Domínios, Tethers, Hitstop, Inversão de Cor) + fallback `ProceduralSkillVfxSynthesizer`** | **Padrão absoluto para qualquer geração de sprite no projeto** (exceções em nuvem como Nano Banana somente sob pedido explícito do usuário). **Zero** uso de efeitos mágicos de `PixelArt/` ou `otsp`. |
| **Persistência Relacional Assíncrona** | **`Microsoft.Data.Sqlite` `11.0.1` (WAL local)** + abstração pronta para **PostgreSQL (`Npgsql`)** | Tabelas relacionais `accounts` (`1:N`) `characters`, zero I/O no tick loop, zero `DROP TABLE`. |
| **Dados & Hot-Reload** | **JSON versionado + Compilador `.pak` (SHA-256 + Brotli)** | Publicável em servidor rodando sem novo deploy. |
| **Testes** | **xUnit `2.9.3`** (`Slopia.Tests`) | Determinismo, schemas, anti-IP, grid/LoS, hot-reload e Índice de Poder. |
