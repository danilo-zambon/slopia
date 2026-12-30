# 20 — Guia de Estilo de Arte (Estilo Clássico do Tibia)

## Estratégia de Produção Aprovada
- **Base Principal:** Pacote de sprites já presente no projeto (`data/sprites/otsp/`, licença **CC BY 4.0** com créditos em `data/sprites/otsp/AUTHORS.md`, e `data/sprites/monsters/`).
- **Complementos Gerados:** Ativos faltantes (transições de terreno, estágios de decomposição de corpos, molduras de raridade, props regionais das 5 emoções, ícones e novos monstros/outfits) são gerados com base na estética do pacote do projeto e passam obrigatoriamente por **revisão visual** e pelo **`ArtStyleValidator`** antes de entrarem em produção.
- **VFX de Skills (Atualizado — Padrão Anime 2D HD):** Sprite sheets 2D em alta definição (`128×128` a `384×384`, RGBA 32-bit completo sem limitação de 216 cores) gerados offline pelo Nano Banana em `data/sprites/vfx/` (com `vfx_manifest.json` e registro em `data/art/provenance_manifest.json`), renderizados em múltiplos passes no cliente (`AlphaBlend` para núcleos opacos/estruturas de domínio + `BlendState.Additive` com *LinearClamp* para brilho/energia anime, tethers, pós-imagens, hitstop e flash de inversão de cor). `ProceduralSkillVfxSynthesizer` permanece apenas como fallback para habilidades internas de monstros.

## Regras Visuais Invioláveis
1. **Grade e Perspectiva:** Tile base `32×32`, área visível `15×11` (personagem ao centro), visão oblíqua ~45° (topo + face lateral esquerda/frente), projeção para cima e para a esquerda, âncora no canto inferior direito para sprites maiores que 1 tile, **ampliação somente por fatores inteiros** (`1× = 32px`, `2× = 64px`, `PointClamp`).
2. **Tamanhos:** Piso/item/projétil/ícone `32×32`; personagem/monstro pequeno `32×32` a `64×64` (1 tile); monstro grande/boss `64×64`; boss excepcional `96×96` ou `128×128`; paredes/construções modulares até `64×64`.
3. **Luz, Sombra e Contorno:** Luz vinda do **noroeste (topo-esquerda)**; contorno escuro de `1px` em criaturas e itens (nunca em pisos); sombra curta para baixo e direita; 3–5 tons por material; **sem anti-serrilhado** contra fundo transparente.
4. **Paleta Mestra (216 Cores):** Validada automaticamente por `MasterPalette216` e `ArtStyleValidator`. Tons terrosos/pouco saturados no cenário; cores vivas reservadas a magia, itens raros e perigo.
5. **Personagens e Monstros:** 4 direções desenhadas (`N/E/S/W`), parado + caminhada (8 quadros), máscara de 4 zonas de cor personalizáveis (cabeça, roupa principal, secundária, detalhe), acessórios/montarias em camadas separadas; monstros com corpo morto em **3 estágios de decomposição**.
6. **Camadas, Andares e Luz:** Ordem fixa `piso → borda/transição → objetos → itens empilhados → criaturas → efeitos`. Andares superiores cobrem inferiores e somem ao entrar; cavernas escuras com luz ao redor de tochas/magias e ciclo dia/noite.
7. **Modelo de Prompt para Complementos Gerados:**
   > `Original 2D MMORPG pixel art, retro medieval fantasy, oblique top-down view, [TAMANHO] sprite, [DESCRIÇÃO], facing [DIREÇÃO], light from top-left, 1px dark outline, muted earthy palette, hand-pixelled texture, no anti-aliasing, transparent background.`
8. **Proveniência:** Todo arquivo de arte é registrado em `data/art/provenance_manifest.json` com ferramenta, prompt/origem, licença e status de revisão.
