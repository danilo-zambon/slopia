const state = {
  csrfToken: null,
  username: null,
  meta: null,
  skills: [],
  selectedSkillId: null,
  selectedDetail: null,
  checkedVersionIds: new Set(),
  activeTab: 'review',
  vfxTimers: new Map(),
  editorDraft: null,
  editorGlossary: {},
  editorPrivateRef: null,
  editorIsNew: false,
  lastDiff: null
};

const STATUS_LABELS = {
  PendingReview: 'Pendente',
  Approved: 'Aprovada',
  Rejected: 'Reprovada',
  Deferred: 'Adiada',
  NeedsReformulation: 'Reformular',
  Published: 'Publicada'
};

function formatStatusLabel(st) {
  return STATUS_LABELS[st] || st;
}

const $ = (id) => document.getElementById(id);

function showToast(msg, isError = false) {
  const el = $('toast');
  el.textContent = msg;
  el.style.borderColor = isError ? 'var(--danger)' : 'var(--accent)';
  el.classList.remove('hidden');
  clearTimeout(el._t);
  el._t = setTimeout(() => el.classList.add('hidden'), 4200);
}

async function api(url, opts = {}) {
  const headers = { ...(opts.headers || {}) };
  if (opts.body && !(opts.body instanceof FormData)) {
    headers['Content-Type'] = 'application/json';
  }
  if (state.csrfToken && ['POST', 'PUT', 'DELETE'].includes((opts.method || 'GET').toUpperCase())) {
    headers['X-Studio-Csrf'] = state.csrfToken;
  }
  const res = await fetch(url, { ...opts, headers });
  const data = await res.json().catch(() => ({}));
  if (!res.ok) throw new Error(data.error || `Erro HTTP ${res.status}`);
  return data;
}

function esc(s) {
  return String(s ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
}

// --- AUTH ---
async function checkAuth() {
  const st = await api('/api/auth/status');
  if (st.authenticated) {
    state.csrfToken = st.csrfToken;
    state.username = st.username;
    $('userLabel').textContent = `${st.username} (${st.role})`;
    $('loginView').classList.add('hidden');
    $('appView').classList.remove('hidden');
    await bootstrapStudio();
  } else {
    $('loginView').classList.remove('hidden');
    $('appView').classList.add('hidden');
  }
}

$('loginForm').addEventListener('submit', async (e) => {
  e.preventDefault();
  $('loginError').textContent = '';
  try {
    const res = await api('/api/auth/login', {
      method: 'POST',
      body: JSON.stringify({ username: $('loginUser').value, password: $('loginPass').value })
    });
    state.csrfToken = res.csrfToken;
    state.username = res.username;
    await checkAuth();
  } catch (err) {
    $('loginError').textContent = err.message;
  }
});

$('btnLogout').addEventListener('click', async () => {
  await api('/api/auth/logout', { method: 'POST' });
  state.csrfToken = null;
  await checkAuth();
});

// --- BOOTSTRAP & TABS ---
async function bootstrapStudio() {
  state.meta = await api('/api/catalog/metadata');
  populateFilterSelects();
  $('fStatus').value = 'Published';
  await loadSkills();
}

function populateFilterSelects() {
  const fill = (id, items, getVal, getLabel, placeholder) => {
    const sel = $(id);
    sel.innerHTML = `<option value="">${placeholder}</option>` +
      items.map((x) => `<option value="${esc(getVal(x))}">${esc(getLabel(x))}</option>`).join('');
  };
  fill('fAnime', state.meta.animes, (a) => a.workCode, (a) => `${a.title} (${a.count})`, 'Anime (todos)');
  fill('fTree', state.meta.trees, (t) => t.id, (t) => t.name, 'Árvore (todas)');
  fill('fRarity', state.meta.rarities, (r) => r.grade, (r) => `${r.grade} (${r.minPowerIndex}..${r.maxPowerIndex})`, 'Grau (todos)');
  const visibleStatuses = (state.meta.statuses || []).filter((s) => s !== 'PendingReview');
  fill('fStatus', visibleStatuses, (s) => s, (s) => formatStatusLabel(s), 'Status (todos)');
  fill('fIndividuality', state.meta.phenomena, (p) => p, (p) => p, 'Individualidade');
}

function switchTab(tab) {
  state.activeTab = tab;
  document.querySelectorAll('#navTabs button').forEach((b) => b.classList.toggle('active', b.dataset.tab === tab));
  ['review', 'editor', 'arena', 'trees', 'publish'].forEach((t) => $(`tab-${t}`).classList.toggle('hidden', t !== tab));
  if (tab === 'editor') renderEditorTab();
  if (tab === 'arena') renderArenaTab();
  if (tab === 'trees') loadTreesTab();
  if (tab === 'publish') loadPublishTab();
}

$('navTabs').addEventListener('click', (e) => {
  const btn = e.target.closest('button[data-tab]');
  if (btn) switchTab(btn.dataset.tab);
});

// --- SKILL LIST & FILTERS ---
async function loadSkills() {
  const params = new URLSearchParams();
  if ($('fAnime').value) params.set('anime', $('fAnime').value);
  if ($('fTree').value) params.set('tree', $('fTree').value);
  if ($('fRarity').value) params.set('rarity', $('fRarity').value);
  if ($('fStatus').value) params.set('status', $('fStatus').value);
  if ($('fIndividuality').value) params.set('individuality', $('fIndividuality').value);
  if ($('fCharacter').value.trim()) params.set('character', $('fCharacter').value.trim());
  if ($('fSearch').value.trim()) params.set('q', $('fSearch').value.trim());

  const res = await api(`/api/skills?${params.toString()}`);
  state.skills = res.items;
  $('skillCountLabel').textContent = `${res.total} skill${res.total === 1 ? '' : 's'}`;
  syncStatusPills($('fStatus').value);
  updateBatchSelectionBar();
  renderSkillList();
  if (state.skills.length > 0 && (!state.selectedSkillId || !state.skills.some((s) => s.skillId === state.selectedSkillId))) {
    await selectSkill(state.skills[0].skillId);
  } else if (state.skills.length === 0) {
    state.selectedSkillId = null;
    state.selectedDetail = null;
    $('skillDetailPane').innerHTML = '<div class="card"><p style="color:var(--muted)">Nenhuma skill encontrada para os filtros selecionados.</p></div>';
  }
}

function syncStatusPills(currentStatus) {
  document.querySelectorAll('#statusPills button.pill').forEach((btn) => {
    btn.classList.toggle('active', (btn.dataset.status || '') === (currentStatus || ''));
  });
}

function updateBatchSelectionBar() {
  const count = state.checkedVersionIds.size;
  const bar = $('batchSelectionBar');
  if (bar) {
    bar.classList.toggle('hidden', count === 0);
    $('batchSelectedCount').textContent = `${count} selecionada${count === 1 ? '' : 's'}`;
  }
  const chkAll = $('chkSelectAllVisible');
  if (chkAll) {
    chkAll.checked = state.skills.length > 0 && state.skills.every((s) => state.checkedVersionIds.has(s.versionId));
  }
}

$('statusPills')?.addEventListener('click', (e) => {
  const btn = e.target.closest('button.pill');
  if (!btn) return;
  $('fStatus').value = btn.dataset.status || '';
  loadSkills();
});

$('btnClearFilters')?.addEventListener('click', () => {
  ['fAnime', 'fTree', 'fRarity', 'fIndividuality', 'fCharacter', 'fSearch'].forEach((id) => { $(id).value = ''; });
  $('fStatus').value = 'Published';
  loadSkills();
});

$('chkSelectAllVisible')?.addEventListener('change', (e) => {
  if (e.target.checked) {
    state.skills.forEach((s) => state.checkedVersionIds.add(s.versionId));
  } else {
    state.skills.forEach((s) => state.checkedVersionIds.delete(s.versionId));
  }
  updateBatchSelectionBar();
  renderSkillList();
});

$('btnClearSelection')?.addEventListener('click', () => {
  state.checkedVersionIds.clear();
  updateBatchSelectionBar();
  renderSkillList();
});

async function runBatchReview(decision) {
  const versionIds = Array.from(state.checkedVersionIds);
  if (versionIds.length === 0) return;
  try {
    const res = await api('/api/skills/batch-review', {
      method: 'POST',
      body: JSON.stringify({ versionIds, decision })
    });
    const label = formatStatusLabel(decision);
    showToast(`${res.updatedCount} skill(s) marcada(s) como ${label}.${res.error ? ` Avisos: ${res.error}` : ''}`);
    state.checkedVersionIds.clear();
    updateBatchSelectionBar();
    const curId = state.selectedSkillId;
    await loadSkills();
    if (curId && state.skills.some((s) => s.skillId === curId)) {
      await selectSkill(curId);
    }
  } catch (err) {
    showToast(err.message, true);
  }
}

$('btnBatchApprove')?.addEventListener('click', () => runBatchReview('Approved'));
$('btnBatchReject')?.addEventListener('click', () => runBatchReview('Rejected'));
$('btnBatchPending')?.addEventListener('click', () => runBatchReview('PendingReview'));

['fAnime', 'fTree', 'fRarity', 'fStatus', 'fIndividuality'].forEach((id) => $(id).addEventListener('change', loadSkills));
['fSearch', 'fCharacter'].forEach((id) => $(id).addEventListener('input', () => { clearTimeout(window._ft); window._ft = setTimeout(loadSkills, 180); }));

function statusBadge(st) {
  const cls = st === 'Published' || st === 'Approved' ? 'ok' : st === 'Rejected' ? 'danger' : 'warn';
  return `<span class="badge ${cls}">${esc(formatStatusLabel(st))}</span>`;
}

function renderSkillList() {
  const el = $('skillList');
  if (state.skills.length === 0) {
    el.innerHTML = '<div style="padding:14px;color:var(--muted);text-align:center;">Nenhuma skill neste filtro.</div>';
    return;
  }
  el.innerHTML = state.skills.map((s) => {
    const isChecked = state.checkedVersionIds.has(s.versionId);
    return `
      <div class="skill-item ${s.skillId === state.selectedSkillId ? 'selected' : ''} ${isChecked ? 'checked' : ''}" data-id="${esc(s.skillId)}">
        <input type="checkbox" class="skill-chk" data-vid="${s.versionId}" ${isChecked ? 'checked' : ''} title="Selecionar para ação em lote" />
        <div class="skill-item-body">
          <div class="row">
            <strong>${esc(s.name)}</strong>
            ${statusBadge(s.status)}
          </div>
          <div class="row meta">
            <span>${esc(s.grade)} · PI ${s.powerIndex} · v${s.versionNumber}</span>
            <span>${esc(s.animeTitle || s.powerSourceName)}</span>
          </div>
        </div>
      </div>
    `;
  }).join('');
}

$('skillList').addEventListener('click', (e) => {
  const chk = e.target.closest('input.skill-chk');
  if (chk) {
    e.stopPropagation();
    const vid = Number(chk.dataset.vid);
    if (chk.checked) state.checkedVersionIds.add(vid);
    else state.checkedVersionIds.delete(vid);
    updateBatchSelectionBar();
    chk.closest('.skill-item')?.classList.toggle('checked', chk.checked);
    return;
  }
  const item = e.target.closest('.skill-item');
  if (item) selectSkill(item.dataset.id);
});

// --- VFX CANVAS RENDERER (MESMO RENDERIZADOR DO JOGO) ---
async function renderVfxIntoCanvas(canvasId, visual, phase = 'Combined', zoom = 2) {
  const canvas = $(canvasId);
  if (!canvas) return;
  if (state.vfxTimers.has(canvasId)) {
    clearInterval(state.vfxTimers.get(canvasId));
    state.vfxTimers.delete(canvasId);
  }
  const sheet = await api('/api/vfx/render', {
    method: 'POST',
    body: JSON.stringify({ visual, phase, frameSize: 64 })
  });
  const raw = Uint8Array.from(atob(sheet.rgbaBase64), (c) => c.charCodeAt(0));
  const off = document.createElement('canvas');
  off.width = sheet.width;
  off.height = sheet.height;
  const octx = off.getContext('2d');
  octx.putImageData(new ImageData(new Uint8ClampedArray(raw), sheet.width, sheet.height), 0, 0);

  canvas.width = sheet.frameSize * zoom;
  canvas.height = sheet.frameSize * zoom;
  const ctx = canvas.getContext('2d');
  ctx.imageSmoothingEnabled = false;

  let frame = 0;
  const drawFrame = () => {
    ctx.clearRect(0, 0, canvas.width, canvas.height);
    ctx.drawImage(off, frame * sheet.frameSize, 0, sheet.frameSize, sheet.frameSize, 0, 0, canvas.width, canvas.height);
    frame = (frame + 1) % sheet.frameCount;
  };
  drawFrame();
  const timer = setInterval(drawFrame, Math.max(40, sheet.frameDurationMs));
  state.vfxTimers.set(canvasId, timer);
  return sheet;
}

// --- DETAIL VIEW ---
async function selectSkill(skillId, versionId = null) {
  state.selectedSkillId = skillId;
  state.lastDiff = null;
  renderSkillList();
  const url = versionId ? `/api/skills/${encodeURIComponent(skillId)}?versionId=${versionId}` : `/api/skills/${encodeURIComponent(skillId)}`;
  state.selectedDetail = await api(url);
  const versions = await api(`/api/skills/${encodeURIComponent(skillId)}/versions`);
  renderDetailPane(state.selectedDetail, versions.versions);
}

function renderTileMaskHtml(mask) {
  if (!mask || !mask.rows?.length) return '<span style="color:var(--muted)">Sem máscara 2D (alvo único / self)</span>';
  const cols = Math.max(...mask.rows.map((r) => r.length));
  const cells = mask.rows.flatMap((row) => [...row.padEnd(cols, '.')].map((ch) => {
    const cls = ch === 'C' ? 'center' : ch === '1' ? 'hit' : '';
    return `<div class="mask-cell ${cls}" title="${ch}"></div>`;
  })).join('');
  return `<div class="mask-grid" style="grid-template-columns:repeat(${cols}, 16px)">${cells}</div>`;
}

function renderDetailPane(d, versionHistory) {
  const sk = d.skill;
  const evalPi = d.autoReview.powerEvaluation;
  const piPct = d.bandMaxPowerIndex > 0 ? Math.min(100, Math.round((evalPi?.effectivePowerIndex || 0) / d.bandMaxPowerIndex * 100)) : 0;
  const priv = d.privateReference;

  $('skillDetailPane').innerHTML = `
    <div class="card">
      <div style="display:flex;justify-content:space-between;align-items:flex-start;gap:12px;flex-wrap:wrap;">
        <div>
          <h2 style="margin-bottom:4px;">${esc(d.name)} <span style="color:var(--muted);font-weight:400;">(${esc(d.skillId)})</span></h2>
          <p style="margin:0 0 8px;color:var(--muted);">${esc(d.description)}</p>
          <div style="display:flex;gap:6px;flex-wrap:wrap;">
            ${statusBadge(d.status)}
            <span class="badge accent">${esc(d.approvalCategory)} ${d.requiresIndividualApproval ? '· 1-a-1 obrigatória' : '· Lote permitido'}</span>
            <span class="badge">v${d.versionNumber} de ${d.totalVersions}</span>
            <span class="badge">Árvore: ${esc(d.treePositionLabel)} ${d.constellationRing != null ? `(Anel ${d.constellationRing})` : ''}</span>
            <span class="badge">Origem: ${esc(d.origin.kind)}${d.origin.itemRarityLabel ? ` · Raridade: ${esc(d.origin.itemRarityLabel)}` : ''}${d.origin.itemRarity ? ` (${esc(d.origin.itemRarity)})` : ''}${d.origin.itemBossExclusive ? ' · Boss' : ''}</span>
          </div>
        </div>
        <div>
          <select id="versionSelect">
            ${versionHistory.map((v) => `<option value="${v.versionId}" ${v.versionId === d.versionId ? 'selected' : ''}>v${v.versionNumber} — ${esc(v.status)}${v.isPublished ? ' (PUBLICADA)' : ''}</option>`).join('')}
          </select>
        </div>
      </div>

      <div class="actions-bar">
        <button class="ok" id="btnApprove">✓ Aprovar (A)</button>
        <button class="danger" id="btnReject">✕ Reprovar (R)</button>
        <button class="warn" id="btnPending">↺ Voltar p/ Pendente (P)</button>
        <button id="btnDefer">Adiar (D)</button>
        <button id="btnEditManual">Editar Manualmente (E)</button>
        <button id="btnEditVfx">Editar VFX (V)</button>
        <button class="primary" id="btnTestArena">Testar na Arena 20 Hz (T)</button>
      </div>

      <div style="display:flex;gap:8px;margin-top:8px;">
        <input id="suggestionInput" style="flex:1;" placeholder="Sugestão de melhoria (F): ex. reduzir recarga em 500ms ou exigir marca ativa..." />
        <button id="btnSendSuggestion">Enviar p/ Reformulação → Nova Versão</button>
      </div>
      <div id="diffContainer" style="margin-top:10px;"></div>
    </div>

    <div class="grid-2">
      <div class="card vfx-box">
        <h3>Animação (Renderizador Real do Jogo)</h3>
        <canvas id="detailVfxCanvas" class="pixel-canvas"></canvas>
        <div style="display:flex;gap:6px;align-items:center;">
          <select id="detailVfxPhase">
            <option value="Combined">Combinado</option>
            <option value="Projectile">Projétil</option>
            <option value="Impact">Impacto</option>
            <option value="AreaField">Área</option>
          </select>
          <span style="font-size:11px;color:var(--muted);">${esc(sk.visual.archetype)} · ${sk.visual.frameCount}f · ${sk.visual.frameDurationMs}ms</span>
        </div>
        <div style="margin-top:6px;text-align:center;">
          <div style="font-size:11px;color:var(--muted);margin-bottom:4px;">Área / TileMask (${esc(sk.tileMaskId || 'Nenhuma')})</div>
          ${renderTileMaskHtml(d.tileMask)}
        </div>
      </div>

      <div class="card">
        <h3>Referência Privada &amp; Parecer Automático</h3>
        ${priv ? `
          <div style="padding:8px;border:1px solid var(--private);border-radius:6px;margin-bottom:10px;background:#1a1324;">
            <span class="badge private">REFERÊNCIA PRIVADA — NUNCA VAI AO JOGO</span>
            <div class="kv"><span>Anime</span><strong>${esc(priv.animeTitle)}</strong></div>
            <div class="kv"><span>Personagem (${esc(priv.characterRole)})</span><strong>${esc(priv.characterName)}</strong></div>
            <div class="kv"><span>Técnica Inspiradora</span><strong>${esc(priv.techniqueName)}</strong></div>
          </div>
        ` : `<p style="color:var(--muted)">Sem referência privada vinculada.</p>`}
        <div class="kv"><span>Portões 1–4</span><strong style="color:${d.autoReview.passedAllGates ? 'var(--ok)' : 'var(--danger)'}">${d.autoReview.passedAllGates ? 'APROVADO' : 'REPROVADO'}</strong></div>
        <div class="kv"><span>Diversão</span><strong>${d.autoReview.funScore}/100</strong></div>
        <p style="font-size:12px;color:var(--muted);margin:4px 0 8px;">${esc(d.autoReview.funSummary)}</p>
        <div class="kv"><span>Fidelidade</span><strong>${d.autoReview.fidelityScore}/100</strong></div>
        <p style="font-size:12px;color:var(--muted);margin:4px 0 8px;">${esc(d.autoReview.fidelitySummary)}</p>
        <div class="kv"><span>Simulador 20 Hz</span><strong>${d.autoReview.simulation.passed ? 'OK' : 'FALHOU'} (Dano ${d.autoReview.simulation.totalDamageDealt}, Cura/Esc ${d.autoReview.simulation.totalHealingOrShieldDone}, CC ${(d.autoReview.simulation.targetControlLockRatio * 100).toFixed(0)}%)</strong></div>
        ${d.autoReview.alerts.length ? `<div style="margin-top:8px;">${d.autoReview.alerts.map((a) => `<div class="badge ${a.severity === 'Error' ? 'danger' : 'warn'}" style="display:block;margin:3px 0;border-radius:4px;">[${esc(a.category)}] ${esc(a.message)}</div>`).join('')}</div>` : ''}
      </div>
    </div>

    <div class="grid-2">
      <div class="card">
        <h3>Atributos &amp; Mecânicas</h3>
        <div class="kv"><span>Fonte de Poder / Árvore</span><strong>${esc(d.origin.powerSourceName)}</strong></div>
        <div class="kv"><span>Grau</span><strong>${esc(sk.grade)}</strong></div>
        <div class="kv"><span>Mira (Targeting)</span><strong>${esc(sk.targeting)}</strong></div>
        <div class="kv"><span>Alcance / LoS</span><strong>${sk.rangeSqm} sqm · ${sk.requiresLineOfSight ? 'Exige LoS' : 'Ignora LoS'}</strong></div>
        <div class="kv"><span>Recarga / Cast / Delay</span><strong>${sk.cooldownMs}ms / ${sk.castTimeMs}ms / ${sk.impactDelayMs}ms</strong></div>
        <div class="kv"><span>Custo Recurso / % HP</span><strong>${sk.resourceCost} / ${(sk.hpPercentCost * 100).toFixed(1)}%</strong></div>
        <div class="kv"><span>Exaustão</span><strong>${esc(sk.exhaustGroupId)}</strong></div>
        <h4 style="margin:10px 0 4px;">Efeitos (${sk.effects.length})</h4>
        ${sk.effects.map((ef) => `<div style="font-size:12px;padding:3px 0;border-bottom:1px solid #222;"><strong>${esc(ef.op)}</strong> · ${esc(ef.element)} · ${ef.potencyMultiplier}× (${esc(ef.scalingStat)}) · Dur ${ef.durationMs}ms · Raio ${ef.radiusSqm}sqm</div>`).join('')}
        ${sk.conditions.length ? `<h4 style="margin:10px 0 4px;">Condições</h4>${sk.conditions.map((c) => `<div style="font-size:12px;">${esc(c.kind)} (${c.thresholdValue}) ${esc(c.requiredTag || '')}</div>`).join('')}` : ''}
        ${sk.composablePieces?.length ? `<h4 style="margin:10px 0 4px;">Peças Componíveis (${sk.composablePieces.length})</h4>${sk.composablePieces.map((p) => `<span class="badge accent" style="margin:2px;">${esc(p.kind)}</span>`).join('')}` : ''}
      </div>

      <div class="card">
        <h3>Índice de Poder &amp; Comparação</h3>
        <div class="kv"><span>PowerIndex Efetivo</span><strong>${evalPi ? evalPi.effectivePowerIndex.toFixed(2) : '-'} (Faixa ${d.bandMinPowerIndex}..${d.bandMaxPowerIndex})</strong></div>
        <div class="kv"><span>Bruto / Divisor / Restrições</span><strong>${evalPi ? `${evalPi.rawOutputScore.toFixed(1)} / ${evalPi.constraintDivisor.toFixed(2)} / ${evalPi.activeConstraintCount}` : '-'}</strong></div>
        <div class="pi-bar-track"><div class="pi-bar-fill ${evalPi?.isApproved ? '' : 'out'}" style="width:${piPct}%"></div></div>
        <table>
          <thead><tr><th>Skill Parecida</th><th>Grau</th><th>PI</th><th>Δ</th></tr></thead>
          <tbody>
            ${d.similarSkills.map((s) => `<tr><td><a href="#" data-jump="${esc(s.skillId)}" style="color:var(--accent)">${esc(s.name)}</a></td><td>${esc(s.grade)}</td><td>${s.powerIndex}</td><td>${s.deltaPercent >= 0 ? '+' : ''}${s.deltaPercent}%</td></tr>`).join('')}
          </tbody>
        </table>
        <h4 style="margin:12px 0 4px;">Combos &amp; Pontes Relacionados</h4>
        <div style="font-size:12px;">
          <div><strong>Pontes:</strong> ${d.combosAndBridges.bridgeNodes.map((b) => `${esc(b.name)} (Anel ${b.ring})`).join(', ') || 'Nenhuma'}</div>
          <div><strong>Ressonâncias:</strong> ${d.combosAndBridges.resonances.map((r) => `${esc(r.name)} (${esc(r.first)}+${esc(r.second)})`).join(', ') || 'Nenhuma'}</div>
          <div><strong>Sinergias de Marca:</strong> ${d.combosAndBridges.markSynergies.map((m) => `${esc(m.name)} [${esc(m.sharedTag)}]`).join(', ') || 'Nenhuma'}</div>
        </div>
      </div>
    </div>
  `;

  renderVfxIntoCanvas('detailVfxCanvas', sk.visual, 'Combined', 2);
  $('detailVfxPhase').addEventListener('change', (e) => renderVfxIntoCanvas('detailVfxCanvas', sk.visual, e.target.value, 2));
  $('versionSelect').addEventListener('change', (e) => selectSkill(d.skillId, Number(e.target.value)));
  $('btnApprove').addEventListener('click', () => reviewCurrent('Approved'));
  $('btnReject').addEventListener('click', () => reviewCurrent('Rejected'));
  $('btnPending').addEventListener('click', () => reviewCurrent('PendingReview'));
  $('btnDefer').addEventListener('click', () => reviewCurrent('Deferred'));
  $('btnSendSuggestion').addEventListener('click', sendSuggestion);
  $('btnEditManual').addEventListener('click', () => openInEditor(d, false));
  $('btnEditVfx').addEventListener('click', () => openInEditor(d, false));
  $('btnTestArena').addEventListener('click', () => switchTab('arena'));
  $('skillDetailPane').querySelectorAll('a[data-jump]').forEach((a) => a.addEventListener('click', (e) => { e.preventDefault(); selectSkill(a.dataset.jump); }));
}

async function reviewCurrent(decision) {
  if (!state.selectedDetail) return;
  try {
    await api(`/api/skills/${encodeURIComponent(state.selectedDetail.skillId)}/versions/${state.selectedDetail.versionId}/review`, {
      method: 'POST',
      body: JSON.stringify({ decision })
    });
    showToast(`Skill marcada como ${decision}.`);
    await loadSkills();
    await selectSkill(state.selectedDetail.skillId, state.selectedDetail.versionId);
  } catch (err) {
    showToast(err.message, true);
  }
}

async function sendSuggestion() {
  if (!state.selectedDetail) return;
  const suggestion = $('suggestionInput').value.trim();
  if (!suggestion) return showToast('Digite uma sugestão de melhoria.', true);
  try {
    const res = await api(`/api/skills/${encodeURIComponent(state.selectedDetail.skillId)}/versions/${state.selectedDetail.versionId}/suggest`, {
      method: 'POST',
      body: JSON.stringify({ suggestion, useLocalLlm: true })
    });
    showToast(`Nova versão v${res.newVersion.versionNumber} criada para revisão.`);
    await loadSkills();
    await selectSkill(state.selectedDetail.skillId, res.newVersion.versionId);
    renderDiffBox(res.diff);
  } catch (err) {
    showToast(err.message, true);
  }
}

function renderDiffBox(diff) {
  if (!diff || !$('diffContainer')) return;
  $('diffContainer').innerHTML = `
    <div style="border:1px solid var(--accent);border-radius:6px;padding:10px;background:#101722;">
      <strong>Comparação Antes (v${diff.fromVersionNumber}) × Depois (v${diff.toVersionNumber})</strong>
      <div style="display:flex;gap:16px;margin:8px 0;align-items:center;">
        <div><div style="font-size:11px;color:var(--muted)">Antes</div><canvas id="diffBeforeCanvas" class="pixel-canvas"></canvas></div>
        <div><div style="font-size:11px;color:var(--muted)">Depois</div><canvas id="diffAfterCanvas" class="pixel-canvas"></canvas></div>
      </div>
      <table>
        <thead><tr><th>Campo</th><th>Antes</th><th>Depois</th></tr></thead>
        <tbody>${diff.changes.map((c) => `<tr><td>${esc(c.field)}</td><td style="color:var(--danger)">${esc(c.before)}</td><td style="color:var(--ok)">${esc(c.after)}</td></tr>`).join('')}</tbody>
      </table>
    </div>
  `;
  renderVfxIntoCanvas('diffBeforeCanvas', diff.visualBefore, 'Combined', 1);
  renderVfxIntoCanvas('diffAfterCanvas', diff.visualAfter, 'Combined', 1);
}

// --- EDITOR MANUAL & VFX ---
function openInEditor(detail, isNew) {
  state.editorIsNew = isNew;
  if (isNew) {
    const id = `custom_skill_${Date.now() % 10000}`;
    state.editorDraft = {
      id,
      nameKey: `skill.${id}.name`,
      descriptionKey: `skill.${id}.desc`,
      powerSourceId: state.meta.trees[0].id,
      grade: 'Grade3',
      targeting: 'DirectionalMask',
      exhaustGroupId: state.meta.exhaustGroups[0].id,
      tileMaskId: state.meta.tileMasks[0]?.id || null,
      rangeSqm: 3,
      requiresLineOfSight: true,
      cooldownMs: 3000,
      castTimeMs: 0,
      resourceCost: 25,
      hpPercentCost: 0,
      conditions: [],
      bindingVow: null,
      effects: [{ op: 'DirectDamage', scalingStat: 'Might', potencyMultiplier: 1.4, element: 'Physical', durationMs: 0, tickIntervalMs: 0, radiusSqm: 0, displacementSqm: 0, sureHitInsideDomain: false, statusOrMarkTag: null }],
      visual: { archetype: 'SlashArc', primaryColorHex: '#FF6644', secondaryColorHex: '#551122', accentColorHex: '#FFFFFF', frameCount: 6, frameDurationMs: 65, scale: 1.1, seed: Math.floor(Math.random() * 90000) + 1000, projectileArchetype: null, impactArchetype: null, areaArchetype: null, outlineColorHex: '#14101C', layers: [] },
      impactDelayMs: 0,
      composablePieces: []
    };
    state.editorGlossary = { [state.editorDraft.nameKey]: 'Nova Técnica Original', [state.editorDraft.descriptionKey]: 'Descrição original do universo Slopia.' };
    state.editorPrivateRef = { skillId: id, workCode: 'jjk', animeTitle: 'Jujutsu Kaisen', characterName: '', characterRole: 'Secundario', techniqueName: '', notes: '' };
  } else {
    state.editorDraft = structuredClone(detail.skill);
    state.editorGlossary = structuredClone(detail.glossaryEntries || {});
    state.editorPrivateRef = detail.privateReference ? structuredClone(detail.privateReference) : { skillId: detail.skillId, workCode: 'original', animeTitle: 'Original', characterName: '', characterRole: 'Principal', techniqueName: '', notes: '' };
  }
  switchTab('editor');
}

$('btnNewSkill').addEventListener('click', () => openInEditor(null, true));

function renderEditorTab() {
  if (!state.editorDraft && state.selectedDetail) openInEditor(state.selectedDetail, false);
  const sk = state.editorDraft;
  if (!sk) return;

  const opt = (list, cur) => list.map((x) => `<option value="${esc(x)}" ${x === cur ? 'selected' : ''}>${esc(x)}</option>`).join('');
  $('editorContainer').innerHTML = `
    <div class="grid-2">
      <div class="card">
        <h2>${state.editorIsNew ? 'Criar Nova Skill' : `Editar Skill (${esc(sk.id)}) → Gera Nova Versão`}</h2>
        <div class="form-row">
          <div class="form-field"><label>ID</label><input id="edId" value="${esc(sk.id)}" ${state.editorIsNew ? '' : 'disabled'} /></div>
          <div class="form-field"><label>Nome (PT-BR)</label><input id="edName" value="${esc(state.editorGlossary[sk.nameKey] || '')}" /></div>
          <div class="form-field"><label>Árvore / Fonte</label><select id="edSource">${state.meta.trees.map((t) => `<option value="${esc(t.id)}" ${t.id === sk.powerSourceId ? 'selected' : ''}>${esc(t.name)}</option>`).join('')}</select></div>
          <div class="form-field"><label>Grau</label><select id="edGrade">${opt(state.meta.rarities.map((r) => r.grade), sk.grade)}</select></div>
        </div>
        <div class="form-field" style="margin-bottom:10px;"><label>Descrição (PT-BR)</label><textarea id="edDesc" rows="2">${esc(state.editorGlossary[sk.descriptionKey] || '')}</textarea></div>
        <div class="form-row">
          <div class="form-field"><label>Mira (Targeting)</label><select id="edTargeting">${opt(state.meta.targetingModes, sk.targeting)}</select></div>
          <div class="form-field"><label>TileMask</label><select id="edMask"><option value="">Nenhuma</option>${state.meta.tileMasks.map((m) => `<option value="${esc(m.id)}" ${m.id === sk.tileMaskId ? 'selected' : ''}>${esc(m.id)}</option>`).join('')}</select></div>
          <div class="form-field"><label>Exaustão</label><select id="edExhaust">${state.meta.exhaustGroups.map((e) => `<option value="${esc(e.id)}" ${e.id === sk.exhaustGroupId ? 'selected' : ''}>${esc(e.id)}</option>`).join('')}</select></div>
          <div class="form-field"><label>Alcance (sqm)</label><input id="edRange" type="number" value="${sk.rangeSqm}" /></div>
        </div>
        <div class="form-row">
          <div class="form-field"><label>Recarga (ms)</label><input id="edCd" type="number" value="${sk.cooldownMs}" /></div>
          <div class="form-field"><label>Cast (ms)</label><input id="edCast" type="number" value="${sk.castTimeMs}" /></div>
          <div class="form-field"><label>Impact Delay (ms)</label><input id="edDelay" type="number" value="${sk.impactDelayMs}" /></div>
          <div class="form-field"><label>Custo Recurso</label><input id="edCost" type="number" value="${sk.resourceCost}" /></div>
        </div>
        <div class="form-row">
          <div class="form-field"><label>Efeito #1 Op</label><select id="edEfOp">${opt(state.meta.effectOps, sk.effects[0]?.op || 'DirectDamage')}</select></div>
          <div class="form-field"><label>Elemento</label><select id="edEfEl">${opt(state.meta.damageElements, sk.effects[0]?.element || 'Physical')}</select></div>
          <div class="form-field"><label>Multiplicador</label><input id="edEfPot" type="number" step="0.1" value="${sk.effects[0]?.potencyMultiplier || 1.0}" /></div>
          <div class="form-field"><label>Atributo</label><select id="edEfStat">${opt(state.meta.statAttributes, sk.effects[0]?.scalingStat || 'Might')}</select></div>
        </div>
        <div class="actions-bar">
          <button id="btnValidateDraft">Validar Agora</button>
          <button class="primary" id="btnSaveDraft">${state.editorIsNew ? 'Criar Skill (v1)' : 'Salvar Nova Versão'}</button>
        </div>
        <div id="draftValidationBox"></div>
      </div>

      <div class="card">
        <h2>Editor de Efeito Visual (VFX ao Vivo)</h2>
        <div class="vfx-box" style="margin-bottom:10px;">
          <canvas id="editorVfxCanvas" class="pixel-canvas"></canvas>
        </div>
        <div class="form-row">
          <div class="form-field"><label>Arquétipo Principal</label><select id="vfxArch">${opt(state.meta.vfxArchetypes, sk.visual.archetype)}</select></div>
          <div class="form-field"><label>Frames (4..12)</label><input id="vfxFrames" type="number" min="4" max="12" value="${sk.visual.frameCount}" /></div>
          <div class="form-field"><label>Duração Frame (ms)</label><input id="vfxDur" type="number" min="30" max="250" value="${sk.visual.frameDurationMs}" /></div>
          <div class="form-field"><label>Escala</label><input id="vfxScale" type="number" step="0.1" min="0.5" max="2.5" value="${sk.visual.scale}" /></div>
        </div>
        <div class="form-row">
          <div class="form-field"><label>Primária</label><input id="vfxC1" type="color" value="${sk.visual.primaryColorHex}" /></div>
          <div class="form-field"><label>Secundária</label><input id="vfxC2" type="color" value="${sk.visual.secondaryColorHex}" /></div>
          <div class="form-field"><label>Destaque</label><input id="vfxC3" type="color" value="${sk.visual.accentColorHex}" /></div>
          <div class="form-field"><label>Seed</label><input id="vfxSeed" type="number" value="${sk.visual.seed}" /></div>
        </div>
      </div>
    </div>
  `;

  const syncFromForm = () => {
    sk.id = $('edId').value.trim();
    sk.nameKey = state.editorIsNew ? `skill.${sk.id}.name` : sk.nameKey;
    sk.descriptionKey = state.editorIsNew ? `skill.${sk.id}.desc` : sk.descriptionKey;
    state.editorGlossary[sk.nameKey] = $('edName').value;
    state.editorGlossary[sk.descriptionKey] = $('edDesc').value;
    sk.powerSourceId = $('edSource').value;
    sk.grade = $('edGrade').value;
    sk.targeting = $('edTargeting').value;
    sk.tileMaskId = $('edMask').value || null;
    sk.exhaustGroupId = $('edExhaust').value;
    sk.rangeSqm = Number($('edRange').value);
    sk.cooldownMs = Number($('edCd').value);
    sk.castTimeMs = Number($('edCast').value);
    sk.impactDelayMs = Number($('edDelay').value);
    sk.resourceCost = Number($('edCost').value);
    sk.effects[0] = { ...sk.effects[0], op: $('edEfOp').value, element: $('edEfEl').value, potencyMultiplier: Number($('edEfPot').value), scalingStat: $('edEfStat').value };
    sk.visual = { ...sk.visual, archetype: $('vfxArch').value, frameCount: Number($('vfxFrames').value), frameDurationMs: Number($('vfxDur').value), scale: Number($('vfxScale').value), primaryColorHex: $('vfxC1').value, secondaryColorHex: $('vfxC2').value, accentColorHex: $('vfxC3').value, seed: Number($('vfxSeed').value) };
  };

  const runLiveValidate = async () => {
    syncFromForm();
    renderVfxIntoCanvas('editorVfxCanvas', sk.visual, 'Combined', 2);
    try {
      const res = await api('/api/skills/validate-draft', {
        method: 'POST',
        body: JSON.stringify({ skill: sk, glossaryEntries: state.editorGlossary, privateReference: state.editorPrivateRef })
      });
      const v = res.verdict;
      $('draftValidationBox').innerHTML = `
        <div class="badge ${v.passedAllGates ? 'ok' : 'danger'}">${v.passedAllGates ? 'VÁLIDO NOS 4 PORTÕES' : 'COM ERROS'}</div>
        <span style="margin-left:8px;">PI: <strong>${v.powerEvaluation?.effectivePowerIndex?.toFixed(2) ?? '-'}</strong> · Diversão ${v.funScore} · Fidelidade ${v.fidelityScore}</span>
        ${v.alerts.map((a) => `<div class="badge ${a.severity === 'Error' ? 'danger' : 'warn'}" style="display:block;margin-top:4px;border-radius:4px;">[${esc(a.category)}] ${esc(a.message)}</div>`).join('')}
      `;
    } catch (err) {
      $('draftValidationBox').innerHTML = `<div class="badge danger">${esc(err.message)}</div>`;
    }
  };

  $('editorContainer').querySelectorAll('input,select,textarea').forEach((el) => el.addEventListener('change', runLiveValidate));
  $('btnValidateDraft').addEventListener('click', runLiveValidate);
  $('btnSaveDraft').addEventListener('click', async () => {
    syncFromForm();
    try {
      const url = state.editorIsNew ? '/api/skills' : `/api/skills/${encodeURIComponent(sk.id)}`;
      const method = state.editorIsNew ? 'POST' : 'PUT';
      const saved = await api(url, { method, body: JSON.stringify({ skill: sk, glossaryEntries: state.editorGlossary, privateReference: state.editorPrivateRef }) });
      showToast(`Skill salva como v${saved.versionNumber} (PendingReview).`);
      await loadSkills();
      switchTab('review');
      await selectSkill(saved.skillId, saved.versionId);
    } catch (err) {
      showToast(err.message, true);
    }
  });

  runLiveValidate();
}

// --- ARENA 20 HZ ---
function renderArenaTab() {
  const skillId = state.selectedSkillId || state.skills[0]?.skillId;
  $('arenaContainer').innerHTML = `
    <div class="card">
      <h2>Arena de Teste 20 Hz (Motor Autoritativo Real)</h2>
      <div class="form-row">
        <div class="form-field"><label>Skill</label><input id="arSkillId" value="${esc(skillId || '')}" /></div>
        <div class="form-field"><label>Cenário</label>
          <select id="arScenario">
            <option value="dummy">Boneco Estático</option>
            <option value="moving_target">Boneco Móvel</option>
            <option value="group_3">Grupo (3 Alvos)</option>
            <option value="boss_3x3">Boss de Treino 3×3</option>
          </select>
        </div>
        <div class="form-field"><label>Direção</label>
          <select id="arFacing"><option>North</option><option>East</option><option>South</option><option>West</option></select>
        </div>
        <div class="form-field"><label>Alvo Offset (X, Y)</label>
          <div style="display:flex;gap:4px;"><input id="arX" type="number" value="0" style="width:65px;" /><input id="arY" type="number" value="-2" style="width:65px;" /></div>
        </div>
      </div>
      <button class="primary" id="btnRunArena">Executar na Arena 20 Hz</button>
    </div>
    <div id="arenaResultBox"></div>
  `;
  $('btnRunArena').addEventListener('click', runArena);
}

async function runArena() {
  try {
    const res = await api('/api/arena/run', {
      method: 'POST',
      body: JSON.stringify({
        skillId: $('arSkillId').value.trim(),
        scenario: $('arScenario').value,
        facing: $('arFacing').value,
        targetOffsetX: Number($('arX').value),
        targetOffsetY: Number($('arY').value),
        durationTicks: 60
      })
    });
    const hits = new Set(res.affectedTiles.map((t) => `${t.x},${t.y}`));
    const cells = [];
    for (let y = -5; y <= 5; y++) {
      for (let x = -5; x <= 5; x++) {
        const ent = res.entities.find((e) => x >= e.x && x < e.x + e.footprintW && y >= e.y && y < e.y + e.footprintH);
        const cls = [hits.has(`${x},${y}`) ? 'hit' : '', ent ? (ent.isCaster ? 'caster' : ent.isBoss ? 'boss' : 'target') : ''].join(' ');
        const lbl = ent ? (ent.isCaster ? 'C' : ent.isBoss ? 'B' : 'T') : '';
        cells.push(`<div class="arena-cell ${cls}" title="(${x},${y})">${lbl}</div>`);
      }
    }
    $('arenaResultBox').innerHTML = `
      <div class="grid-2">
        <div class="card" style="text-align:center;">
          <h3>Grid 11×11 sqm (${res.simulatedTicks} ticks @ 20 Hz)</h3>
          <div class="arena-grid">${cells.join('')}</div>
          <div style="margin-top:8px;font-size:12px;">Dano Total: <strong>${res.totalDamageDealt}</strong> · Cura: <strong>${res.totalHealingDone}</strong> · Tiles Atingidos: <strong>${res.affectedTiles.length}</strong></div>
        </div>
        <div class="card">
          <h3>Entidades &amp; Log de Combate</h3>
          <table><thead><tr><th>Entidade</th><th>HP Antes</th><th>HP Depois</th></tr></thead>
            <tbody>${res.entities.map((e) => `<tr><td>${esc(e.name)} (${e.footprintW}×${e.footprintH})</td><td>${e.hpBefore}</td><td>${e.hpAfter}/${e.maxHp}</td></tr>`).join('')}</tbody>
          </table>
          <div style="max-height:220px;overflow-y:auto;margin-top:10px;font-family:monospace;font-size:11px;">
            ${res.events.map((ev) => `<div>[t=${ev.tick}] ${esc(ev.kind)}: ${esc(ev.summary)}</div>`).join('') || 'Sem eventos.'}
          </div>
        </div>
      </div>
    `;
  } catch (err) {
    showToast(err.message, true);
  }
}

// --- ÁRVORES & LOTE (PASSIVAS) ---
async function loadTreesTab() {
  const data = await api('/api/nodes');
  const passives = data.nodes.filter((n) => !n.requiresIndividualApproval);
  const ones = data.nodes.filter((n) => n.requiresIndividualApproval);

  $('treesContainer').innerHTML = `
    <div class="card">
      <div style="display:flex;justify-content:space-between;align-items:center;">
        <h2>Passivas &amp; Modificadores Simples (Aprovação em Lote Permitida)</h2>
        <button class="ok" id="btnBatchApprovePassives">Aprovar Selecionados em Lote</button>
      </div>
      <table>
        <thead><tr><th><input type="checkbox" id="chkAllPassives" /></th><th>Nó</th><th>Árvore</th><th>Anel</th><th>Bônus</th><th>Situação</th><th>Ação Individual</th></tr></thead>
        <tbody>
          ${passives.map((n) => `<tr>
            <td><input type="checkbox" class="chk-passive" value="${esc(n.nodeId)}" /></td>
            <td><strong>${esc(n.name)}</strong><div style="font-size:11px;color:var(--muted)">${esc(n.description)}</div></td>
            <td>${esc(n.powerSourceId || 'core')}</td>
            <td>${n.ring}</td>
            <td>HP +${n.bonusMaxHp} · Rec +${n.bonusMaxResource} · Atk +${n.bonusAttackPower}</td>
            <td>${statusBadge(n.status)}</td>
            <td><button data-node-approve="${esc(n.nodeId)}">Aprovar</button> <button data-node-defer="${esc(n.nodeId)}">Adiar</button></td>
          </tr>`).join('')}
        </tbody>
      </table>
    </div>
    <div class="card">
      <h2>Nós com Aprovação 1-a-1 Obrigatória (Pontes, Keystones e Ativas)</h2>
      <table>
        <thead><tr><th>Nó</th><th>Categoria</th><th>Árvore</th><th>Skill</th><th>Situação</th><th>Revisão 1-a-1</th></tr></thead>
        <tbody>
          ${ones.map((n) => `<tr>
            <td><strong>${esc(n.name)}</strong></td>
            <td><span class="badge accent">${esc(n.approvalCategory)}</span></td>
            <td>${esc(n.powerSourceId || 'core')}</td>
            <td>${esc(n.grantedSkillId || '-')}</td>
            <td>${statusBadge(n.status)}</td>
            <td><button class="ok" data-node-approve="${esc(n.nodeId)}">Aprovar</button> <button class="warn" data-node-defer="${esc(n.nodeId)}">Adiar</button></td>
          </tr>`).join('')}
        </tbody>
      </table>
    </div>
  `;

  $('chkAllPassives')?.addEventListener('change', (e) => {
    $('treesContainer').querySelectorAll('.chk-passive').forEach((c) => { c.checked = e.target.checked; });
  });
  $('btnBatchApprovePassives')?.addEventListener('click', async () => {
    const ids = [...$('treesContainer').querySelectorAll('.chk-passive:checked')].map((c) => c.value);
    try {
      const r = await api('/api/nodes/batch-approve', { method: 'POST', body: JSON.stringify({ nodeIds: ids }) });
      showToast(`${r.approvedCount} passivas aprovadas em lote.`);
      loadTreesTab();
    } catch (err) { showToast(err.message, true); }
  });
  $('treesContainer').querySelectorAll('[data-node-approve]').forEach((b) => b.addEventListener('click', async () => {
    await api(`/api/nodes/${encodeURIComponent(b.dataset.nodeApprove)}/review`, { method: 'POST', body: JSON.stringify({ decision: 'Approved' }) });
    showToast('Nó aprovado.');
    loadTreesTab();
  }));
  $('treesContainer').querySelectorAll('[data-node-defer]').forEach((b) => b.addEventListener('click', async () => {
    await api(`/api/nodes/${encodeURIComponent(b.dataset.nodeDefer)}/review`, { method: 'POST', body: JSON.stringify({ decision: 'Deferred' }) });
    showToast('Nó adiado.');
    loadTreesTab();
  }));
}

// --- PUBLICAÇÃO ATÔMICA & REVERSÃO ---
async function loadPublishTab() {
  const [readiness, relData] = await Promise.all([api('/api/publish/readiness'), api('/api/publish/releases')]);
  $('publishContainer').innerHTML = `
    <div class="card">
      <h2>Publicação Atômica no Jogo (Hot-Reload sem Reinício)</h2>
      <div class="actions-bar">
        <span class="badge ${readiness.canPublish ? 'ok' : 'danger'}">${readiness.canPublish ? 'PRONTO PARA PUBLICAR' : 'BLOQUEADO POR ÁRVORE INCOMPLETA'}</span>
        <span>Skills prontas: <strong>${readiness.readySkillCount}</strong> · Pendentes (fora do bundle): <strong>${readiness.pendingOrBlockedSkillCount}</strong></span>
      </div>
      <div style="display:flex;gap:8px;margin-top:8px;">
        <input id="pubSummary" style="flex:1;" placeholder="Resumo da publicação (changelog)..." />
        <button class="primary" id="btnPublishAtomic" ${readiness.canPublish ? '' : 'disabled'}>Publicar Bundle .pak Atômico</button>
      </div>
      ${readiness.blockingErrors.length ? `<div style="margin-top:10px;">${readiness.blockingErrors.map((e) => `<div class="badge danger" style="display:block;margin:3px 0;border-radius:4px;">${esc(e)}</div>`).join('')}</div>` : ''}
      <h3 style="margin-top:14px;">Integridade das Árvores</h3>
      <table>
        <thead><tr><th>Árvore</th><th>Nós Aprovados</th><th>Status</th><th>Bloqueios</th></tr></thead>
        <tbody>${readiness.trees.map((t) => `<tr><td>${esc(t.treeId)}</td><td>${t.approvedNodes}/${t.totalNodes}</td><td>${t.isReady ? '<span class="badge ok">Íntegra</span>' : '<span class="badge danger">Incompleta</span>'}</td><td>${esc(t.blockingNodeIds.join(', ') || '-')}</td></tr>`).join('')}</tbody>
      </table>
    </div>
    <div class="card">
      <h2>Histórico de Releases &amp; Reversão</h2>
      <table>
        <thead><tr><th>Release</th><th>SHA-256</th><th>Autor</th><th>Data (UTC)</th><th>Resumo</th><th>Ação</th></tr></thead>
        <tbody>
          ${relData.releases.map((r) => `<tr>
            <td><strong>v${r.releaseNumber}</strong> ${r.isRollback ? '<span class="badge warn">Rollback</span>' : ''}</td>
            <td><code>${esc(r.contentHash.slice(0, 12))}</code></td>
            <td>${esc(r.publishedBy)}</td>
            <td>${esc(new Date(r.publishedAtUtc).toLocaleString('pt-BR'))}</td>
            <td>${esc(r.summary)}</td>
            <td><button data-rollback="${r.releaseNumber}">Reverter para v${r.releaseNumber}</button></td>
          </tr>`).join('') || '<tr><td colspan="6" style="color:var(--muted)">Nenhuma release publicada ainda.</td></tr>'}
        </tbody>
      </table>
    </div>
  `;

  $('btnPublishAtomic')?.addEventListener('click', async () => {
    try {
      const res = await api('/api/publish', { method: 'POST', body: JSON.stringify({ summary: $('pubSummary').value.trim() || null }) });
      showToast(`Release v${res.release.releaseNumber} publicada atomicamente (${res.release.contentHash.slice(0, 12)})!`);
      loadPublishTab();
      loadSkills();
    } catch (err) { showToast(err.message, true); }
  });
  $('publishContainer').querySelectorAll('[data-rollback]').forEach((b) => b.addEventListener('click', async () => {
    try {
      const res = await api(`/api/publish/rollback/${b.dataset.rollback}`, { method: 'POST', body: '{}' });
      showToast(`Revertido atomicamente para release v${b.dataset.rollback} (nova entrada v${res.release.releaseNumber}).`);
      loadPublishTab();
    } catch (err) { showToast(err.message, true); }
  }));
}

// --- ATALHOS DE TECLADO ---
$('btnShortcuts').addEventListener('click', () => $('shortcutsModal').classList.toggle('hidden'));
$('closeShortcuts').addEventListener('click', () => $('shortcutsModal').classList.add('hidden'));

document.addEventListener('keydown', (e) => {
  if (!state.csrfToken) return;
  const tag = (e.target.tagName || '').toLowerCase();
  if (tag === 'input' || tag === 'textarea' || tag === 'select') {
    if (e.key === 'Escape') e.target.blur();
    return;
  }
  if (e.key === '?') { e.preventDefault(); $('shortcutsModal').classList.toggle('hidden'); return; }
  if (e.key === '/') { e.preventDefault(); switchTab('review'); $('fSearch').focus(); return; }
  if (state.activeTab !== 'review') return;

  const idx = state.skills.findIndex((s) => s.skillId === state.selectedSkillId);
  if (e.key === 'j' || e.key === 'ArrowDown') { e.preventDefault(); if (idx + 1 < state.skills.length) selectSkill(state.skills[idx + 1].skillId); }
  else if (e.key === 'k' || e.key === 'ArrowUp') { e.preventDefault(); if (idx > 0) selectSkill(state.skills[idx - 1].skillId); }
  else if (e.key === 'a') { e.preventDefault(); reviewCurrent('Approved'); }
  else if (e.key === 'r') { e.preventDefault(); reviewCurrent('Rejected'); }
  else if (e.key === 'p') { e.preventDefault(); reviewCurrent('PendingReview'); }
  else if (e.key === 'd') { e.preventDefault(); reviewCurrent('Deferred'); }
  else if (e.key === 'f') { e.preventDefault(); $('suggestionInput')?.focus(); }
  else if (e.key === 'e' || e.key === 'v') { e.preventDefault(); if (state.selectedDetail) openInEditor(state.selectedDetail, false); }
  else if (e.key === 't') { e.preventDefault(); switchTab('arena'); }
});

checkAuth();
