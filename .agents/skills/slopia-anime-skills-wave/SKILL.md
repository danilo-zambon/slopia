---
name: slopia-anime-skills-wave
description: >-
  Use this skill whenever the user asks to create new anime-faithful skills,
  add new characters/individualities, run Wave 2+ content expansions, or
  generate/replace HD 2D anime VFX sprite sheets with Nano Banana in Slopia.
---

# Slopia — Fluxo Padrão de Skills Fiéis aos Animes (Onda 2+)

Siga este procedimento completo sempre que adicionar novos personagens, novas ondas ou novas habilidades fiéis a animes no projeto Slopia.

## 1. Pesquisa & Decisões de Design
1. Leia `memory-bank/07-active-context.md` e `docs/28-anime-faithful-choreography-and-hd-vfx.md`.
2. Pesquise cada técnica solicitada via `search_web` para replicar exatamente fases, tempos, colisões, efeitos visuais e contrajogos do anime.
3. Registre as fichas canônicas exclusivamente em `tools/ApprovalStudio/private-references/` (gitignored).
4. **Ativas Passivas (Ligar/Desligar):** Avalie quais técnicas realmente funcionam como estados contínuos no anime e use `AnimeSustainedToggleSpec` (suporta Mana/s progressivo, HP/s progressivo, reserva de HP Máximo e reserva de Mana Máxima enquanto ativas). **Não transforme todas as skills em toggle**; em caso de dúvida, pergunte ao usuário detalhando cada skill candidata.
5. **Regra Inviolável — Zero Atalhos Genéricos (Fidelidade Mecânica Real Acima de Simplificação):**
   - **NUNCA** substitua a mecânica central de um personagem do anime por contadores genéricos, buffs simples (`+% dano`), ou invocações fixas genéricas só para entregar mais rápido.
   - Se a identidade do personagem exige um subsistema próprio de jogo (ex.: **Suguru Geto** capturar monstros reais do mundo, persistir em SQLite, invocar sem limite até morrerem e a IA executar exatamente as skills originais de cada monstro capturado; ou roubo/cópia real de skills de inimigos; ou pactos/adaptações específicas), **construa o subsistema real e data-driven** (mesmo que exija migração de SQLite, nova IA, novo pacote de rede ou mais código/peso em runtime).
   - Antes de começar a implementar qualquer onda, verifique explicitamente se alguma das skills propostas está usando um "atalho aproximado" em vez do comportamento real do anime; se estiver, projete a mecânica verdadeira desde a primeira versão (e pergunte ao usuário se houver ambiguidade de regra de jogo).

## 2. Geração de VFX 2D HD com Nano Banana
1. Lance o subagente `image-generator` em **lotes de no máximo 5 paralelos** (evita `503` transitórios).
2. Regras dos prompts de sprite sheet:
   - `additive_black`: fundo preto puro `#000000`, grade `2x2` sem linhas/bordas/texto/personagens, margem preta generosa em cada quadrante.
   - `chroma_green` (núcleos negros/estruturas opacas/pilares escuros): fundo verde chroma-key plano `#00FF00` sem sombras/gradientes.
   - Centerpieces/domínios/pilares verticais: quadro único (`1x1`).
3. Se o Nano Banana retornar `HTTP 429 RESOURCE_EXHAUSTED`, **não faça retries em loop**: processe o que já foi gerado, mantenha o fallback HD 2D do script para os restantes e informe ao usuário a lista exata e o tempo de reset.
4. Adicione os novos assets em `$copyMap` e `$specs` de `tools/vfx-pipeline/process_vfx_sheets.ps1`, execute:
   `powershell -ExecutionPolicy Bypass -File tools\vfx-pipeline\process_vfx_sheets.ps1`
5. Audite visualmente os PNGs gerados em `data/sprites/vfx/` com `read_file` para confirmar transparência limpa e centralização.

## 3. Catálogo, Coreografia 20 Hz & Anti-IP + Overlay Local
1. Modele cada skill em `data/skills/` usando `SkillChoreographySpec` (canalização `castTimeMs`, orbes móveis, vórtices, wall-slam, domínios, tethers, hitstop, inversão cromática, etc.). Se algum novo comportamento canônico não existir no motor, implemente a primitiva genérica (nunca hardcoded por personagem) em `AuthoritativeWorldLoop.AnimeChoreography.cs`.
2. Integre as novas Individualidades/Variantes na Skill Tree (`data/customization/individualities/`) respeitando `Skill -> Melhoria Tier-1 -> Sub-melhoria Tier-2` e pontes semânticas.
3. **Separação Estrita Anti-IP:**
   - Em `data/i18n/pt-BR.json`, JSONs públicos, código C# e testes: use **apenas nomes/termos adaptados** (`IpLeaks = 0`).
   - Adicione os nomes originais dos animes e falas icônicas **somente** em `data/i18n/pt-BR.local.json` (ignorado pelo `.gitignore`, carregado em memória pelo `GlossaryCatalog`).

## 4. Validação Obrigatória & Versionamento
1. Build Release no Windows sandbox:
   `dotnet build Slopia.sln -c Release --no-restore -p:UseSharedCompilation=false -nr:false -m:1`
2. Validação e empacotamento `.pak`:
   `dotnet run --project tools\ApprovalStudio -c Release --no-build -- validate data`
   `dotnet run --project tools\ApprovalStudio -c Release --no-build -- pack data data\bundles\world_v1.pak`
3. Suíte `xUnit` via `vstest`:
   `dotnet vstest tests\Slopia.Tests\bin\Release\net10.0\Slopia.Tests.dll`
4. Self-checks de runtime:
   `dotnet run --project src\Slopia.Client -c Release --no-build -- --verify-assets`
   `dotnet run --project src\Slopia.Server -c Release --no-build -- --self-check`
5. Confirme que `data/i18n/pt-BR.local.json` continua ignorado (`git check-ignore`), atualize `memory-bank/07-active-context.md`, faça `git commit` semântico e `git push`.
