# 00 — Project Brief (Slopia Tempo Real)

> **Status:** Fase 0 em execução — Transição para Núcleo MMORPG 2D em Tempo Real  
> **Última atualização:** 2026-12-23

## 1. Visão do Produto
MMORPG 2D em **tempo real com jogabilidade de grade idêntica à do Tibia** e sistemas de poderes, custos, condições e evoluções fiéis ao espírito de **18 obras de anime/mangá**, cuja prioridade máxima é **personalização ampla** (*dois personagens iguais devem ser quase impossíveis*).

## 2. Pilares Inegociáveis
1. **Servidor Autoritativo e Determinístico (20 Hz):** O cliente envia apenas intenções; nunca decide dano, acerto, movimento válido, recarga ou loot.
2. **Conteúdo é Dado, Não Código:** Fontes de Poder, skills, matrizes `sqm`, efeitos, árvores, individualidades, itens, monstros e faixas de poder ficam em dados versionados publicáveis por *Content Bundle* sem novo deploy.
3. **Fidelidade e Assimetria Controlada:** Diferença de poder entre skills e personagens é prevista e controlada (sem nivelar tudo). O controle ocorre via **Índice de Poder calculado**, faixas por Grau em dados, custos, recargas, condições, *Votos*, raridade de obtenção e **Simulador Tempo Real**.
4. **Zero IA no Servidor & Anti-IP Estrito:** A IA local (`Ollama`) opera exclusivamente no **Software Privado de Aprovação** (`tools/ApprovalStudio`), gerando apenas JSON validado por schema. Termos do jogo ficam em glossário/`i18n`; nomes de obras, personagens e técnicas originais existem somente no catálogo privado (`tools/ApprovalStudio/private-references/`).
5. **Arte Tibia 2D + VFX Próprios:** Terrenos, paredes, telhados, objetos, itens, Paperdoll, NPCs e monstros utilizam os pacotes existentes em `PixelArt/` e `data/sprites/`, enquanto **100% dos efeitos visuais (VFX) de skills** são sintetizados pelo motor procedural próprio.

## 3. Obras de Inspiração e Ordem de Prioridade
- **Lista Completa (18 fontes):** *Jujutsu Kaisen, Hunter x Hunter, Bleach, One Piece, Frieren, Demon Slayer, Naruto, JoJo’s Bizarre Adventure, Black Clover, Jujutsu Kaisen Modulo, Chainsaw Man, My Hero Academia, Mashle, Berserk, Akashic Records of Bastard Magic Instructor, Tower of God, Tensei Shitara Slime Datta Ken* e *Solo Leveling* (habilidades de personagens principais e secundários).
- **Ordem de Prioridade quando necessário priorizar:**
  1. *Jujutsu Kaisen*
  2. *Hunter x Hunter*
  3. *Bleach*
  4. *Black Clover*
  5. *Jujutsu Kaisen Modulo*
