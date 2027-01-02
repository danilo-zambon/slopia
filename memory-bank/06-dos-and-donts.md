# 06 — O Que Fazer e O Que NÃO Fazer (Regras Invioláveis)

> **Última atualização:** 2026-12-23

## O Que FAZER
- **FAÇA o servidor ser 100% autoritativo e determinístico (20 Hz):** Movimento, colisão, *Line of Sight*, exaustão, dano, status, drops e economia rodam exclusivamente no servidor com `DeterministicRng`.
- **FAÇA todo conteúdo ser dado versionado (`data/` / `.pak`):** Skills, matrizes `sqm`, recursos, árvores, itens, monstros e faixas de poder devem poder ser atualizados via *hot-reload* entre ticks sem novo deploy.
- **FAÇA a assimetria de poder ser fiel e controlada:** Use `PowerIndexCalculator`, faixas por Grau em dados, custos, recargas, condições, *Votos*, raridade e Simulador — **não nivele tudo**.
- **FAÇA todo texto passar pelo Glossário/`i18n`:** Use chaves semânticas (`data/i18n/pt-BR.json`) e valide com `IpLeakScanner`.
- **FAÇA toda geração de novas sprites e VFX usando o Gerador Local Offline (`tools/local-image-gen/generate_slopia_local.py` — ComfyUI + Qwen-Image-Edit-2511):** Este é o padrão obrigatório do projeto para sprites de invocações, animações, criaturas, itens e folhas VFX em `data/sprites/vfx/` e `data/sprites/summons/` (combinados com camadas cinemáticas no cliente). Geradores externos (ex.: Nano Banana) só podem ser usados como exceção quando o usuário pedir explicitamente. Nunca reutilize sprites de efeitos mágicos de `PixelArt/` ou `otsp` nas habilidades.
- **FAÇA persistência assíncrona fora do tick loop:** `accounts (1) : (N) characters`, transações relacionais ACID para economia/morte e *write-behind* sem bloquear os `50 ms` do tick.

## O Que NÃO Fazer
- **NÃO coloque IA/LLM no servidor de jogo nem execute código gerado por IA.**
- **NÃO exponha nomes de obras, personagens ou técnicas de anime/Tibia no jogo ou nos dados públicos.**
- **NÃO reintroduza conceitos de turno, barra BTA ou arena isolada do mapa.**
- **NÃO hardcode classes, skills, árvores, monstros ou itens em classes C#.**
- **NÃO use `DROP TABLE` em migrações de banco nem faça I/O de disco síncrono dentro do tick de 20 Hz.**
