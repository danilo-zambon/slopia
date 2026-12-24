# 19 — Approval Studio Web Privado (`tools/ApprovalStudio.Web`)

## Objetivo
Aplicativo web separado, privado e autenticado para curadoria, revisão, edição manual/visual, simulação em arena 20 Hz e publicação atômica de conteúdo no Slopia sem código, build ou reinício do servidor.

## Como Executar Localmente
- Script direto: `abrir-approval-studio.bat` (padrão `http://127.0.0.1:5088`).
- Variáveis opcionais:
  - `SLOPIA_STUDIO_URL` (padrão `http://127.0.0.1:5088`)
  - `SLOPIA_STUDIO_ADMIN_USER` / `SLOPIA_STUDIO_ADMIN_PASS` (bootstrap de credenciais)
  - `SLOPIA_OLLAMA_URL` / `SLOPIA_OLLAMA_MODEL` (reformulação assistida por IA local)

## Arquitetura & Segurança
- **Isolamento total:** `tools/ApprovalStudio.Web` nunca é referenciado por `Slopia.Server` nem `Slopia.Client`.
- **Autenticação privada:** PBKDF2-SHA256 (`100.000` iterações + salt aleatório), cookie de sessão `HttpOnly; SameSite=Strict` e validação de token `X-Studio-Csrf` em todas as rotas mutáveis (`POST`, `PUT`, `DELETE`).
- **Estado privado:** SQLite em `tools/ApprovalStudio.Web/private-state/studio.db` (ignorado no Git) armazenando usuários, sessões, versões (`v1`, `v2`...), vínculos privados de anime/personagem/técnica, revisão de nós e histórico de releases.
- **Mesmo renderizador do jogo:** núcleo puro de `ProceduralSkillVfxSynthesizer` compartilhado em `src/Slopia.Simulation/Vfx/ProceduralSkillVfxSynthesizer.cs` (com fachada em `Slopia.Client`), gerando no browser os mesmos pixels RGBA das fases `Combined`, `Projectile`, `Impact` e `AreaField`.

## Regras de Aprovação e Publicação
1. **Granularidade:** ativas, keystones, supremas, pontes e skills de item exigem aprovação **1-a-1** (lote bloqueado no backend). Passivas e modificadores simples podem ser aprovados em lote, com opção de abrir cada item.
2. **Versionamento e Reformulação:** editar uma skill publicada ou enviar sugestão de melhoria cria nova versão pendente (`vN+1`) preservando a versão publicada ativa até nova aprovação, com comparação estruturada Antes × Depois (campos + VFX lado a lado).
3. **Arena 20 Hz:** executa `AuthoritativeWorldLoop` isolado contra Boneco Estático, Boneco Móvel, Grupo 3 Alvos e Boss 3×3.
4. **Publicação Atômica e Reversão:** valida 100% dos nós de cada árvore antes de compilar `.pak` via `ApprovalPipeline.ApproveAndCompile` (zero referências privadas), salva snapshot imutável em `data/bundles/releases/` e substitui atomicamente `data/bundles/world_v1.pak`, acionando `LiveBundleReloadWatcher` no servidor vivo. Qualquer release anterior pode ser restaurada em 1 clique.
