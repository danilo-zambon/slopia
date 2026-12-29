using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Slopia.Client.Graphics;
using Slopia.Content;
using Slopia.Contracts;

namespace Slopia.Client.UI;

public enum LoginScreenStage : byte
{
    AuthForm = 0,
    CharacterSelect = 1,
    CreateCharacter = 2
}

public readonly record struct LoginAuthSubmission(
    string Host,
    int Port,
    string Login,
    string Password,
    bool RegisterIfMissing);

/// <summary>
/// Controlador e renderizador das telas de Login, Criacao de Conta, Selecao e Criacao de Personagem.
/// 100% data-driven para Vocacoes e Fontes de Poder; envia apenas intencoes ao servidor TCP autoritativo.
/// </summary>
public sealed class LoginScreenController
{
    private enum AuthField : byte
    {
        Login = 0,
        Password = 1,
        ConfirmPassword = 2,
        Server = 3
    }

    public LoginScreenStage Stage { get; private set; } = LoginScreenStage.AuthForm;
    public bool IsRegisterMode { get; private set; }
    public bool IsBusy { get; private set; }
    public string StatusMessage { get; private set; } = "Entre com sua conta ou crie uma nova para salvar seu progresso.";
    public bool StatusIsError { get; private set; }

    public string LoginInput { get; set; }
    public string PasswordInput { get; set; } = string.Empty;
    public string ConfirmPasswordInput { get; set; } = string.Empty;
    public string ServerAddressInput { get; set; }
    public string CharacterNameInput { get; set; } = string.Empty;

    public string AuthenticatedAccountId { get; private set; } = string.Empty;
    public List<AccountCharacterEntry> Characters { get; } = [];
    public int SelectedCharacterIndex { get; private set; }

    private AuthField _focusedAuthField = AuthField.Login;
    private int _vocationIndex;
    private int _primarySourceIndex;
    private int _secondarySourceIndex = 1;
    private double _lastCharClickSec;
    private int _lastClickedCharIdx = -1;
    private string? _pendingDeleteCharacterId;

    // Retângulos clicáveis calculados pelo layout atual (usados tanto no Draw quanto no HandleInput)
    private Rectangle _tabLoginRect;
    private Rectangle _tabRegisterRect;
    private Rectangle _fieldLoginRect;
    private Rectangle _fieldPasswordRect;
    private Rectangle _fieldConfirmRect;
    private Rectangle _fieldServerRect;
    private Rectangle _submitAuthBtnRect;

    private readonly List<Rectangle> _charRowRects = [];
    private Rectangle _enterWorldBtnRect;
    private Rectangle _openCreateCharBtnRect;
    private Rectangle _deleteCharBtnRect;
    private Rectangle _logoutBtnRect;

    private Rectangle _charNameFieldRect;
    private Rectangle _vocPrevRect;
    private Rectangle _vocNextRect;
    private Rectangle _src1PrevRect;
    private Rectangle _src1NextRect;
    private Rectangle _src2PrevRect;
    private Rectangle _src2NextRect;
    private Rectangle _createCharSubmitRect;
    private Rectangle _createCharBackRect;

    public LoginScreenController()
    {
        var host = Environment.GetEnvironmentVariable("SLOPIA_HOST") ?? "127.0.0.1";
        var port = int.TryParse(Environment.GetEnvironmentVariable("SLOPIA_PORT"), out var p) ? p : 7171;
        ServerAddressInput = $"{host}:{port}";
        LoginInput = Environment.GetEnvironmentVariable("SLOPIA_USER") ?? string.Empty;
    }

    public void SetBusy(string message)
    {
        IsBusy = true;
        StatusIsError = false;
        StatusMessage = message;
    }

    public void SetError(string message)
    {
        IsBusy = false;
        StatusIsError = true;
        StatusMessage = message;
    }

    public void ResetToAuthForm(string? message = null, bool isError = false)
    {
        Stage = LoginScreenStage.AuthForm;
        IsBusy = false;
        AuthenticatedAccountId = string.Empty;
        Characters.Clear();
        SelectedCharacterIndex = 0;
        _pendingDeleteCharacterId = null;
        PasswordInput = string.Empty;
        ConfirmPasswordInput = string.Empty;
        StatusIsError = isError;
        StatusMessage = message ?? "Entre com sua conta ou crie uma nova para salvar seu progresso.";
    }

    public void HandleAuthResult(AuthResultPacket auth)
    {
        IsBusy = false;

        if (!auth.Success)
        {
            StatusIsError = true;
            StatusMessage = TranslateAuthError(auth.ErrorCodeI18nKey);

            // Se já estava autenticado (ex.: erro ao criar personagem com nome repetido), mantém lista atualizada
            if (!string.IsNullOrEmpty(auth.AccountId) && Stage != LoginScreenStage.AuthForm)
            {
                Characters.Clear();
                Characters.AddRange(auth.Characters);
                SelectedCharacterIndex = Math.Clamp(SelectedCharacterIndex, 0, Math.Max(0, Characters.Count - 1));
            }
            return;
        }

        AuthenticatedAccountId = auth.AccountId;
        var previousCount = Characters.Count;
        Characters.Clear();
        Characters.AddRange(auth.Characters);

        if (Stage == LoginScreenStage.CreateCharacter)
        {
            // Seleciona o personagem recém-criado
            var createdIdx = Characters.FindIndex(c => c.Name.Equals(CharacterNameInput.Trim(), StringComparison.OrdinalIgnoreCase));
            SelectedCharacterIndex = createdIdx >= 0 ? createdIdx : Math.Max(0, Characters.Count - 1);
            CharacterNameInput = string.Empty;
            Stage = LoginScreenStage.CharacterSelect;
            StatusIsError = false;
            StatusMessage = "Personagem criado e salvo! Clique em ENTRAR NO MUNDO.";
            return;
        }

        SelectedCharacterIndex = Math.Clamp(SelectedCharacterIndex, 0, Math.Max(0, Characters.Count - 1));
        _pendingDeleteCharacterId = null;
        Stage = LoginScreenStage.CharacterSelect;
        StatusIsError = false;
        StatusMessage = Characters.Count == 0
            ? "Conta conectada! Crie seu primeiro personagem para jogar."
            : (previousCount > Characters.Count
                ? "Personagem excluido com sucesso."
                : (previousCount == 0 ? "Selecione um personagem e clique em ENTRAR NO MUNDO." : "Lista de personagens atualizada."));
    }

    public void HandleTextInput(char ch)
    {
        if (IsBusy)
            return;

        if (Stage == LoginScreenStage.AuthForm)
        {
            if (ch == '\b')
            {
                BackspaceAuthField();
            }
            else if (!char.IsControl(ch))
            {
                AppendAuthField(ch);
            }
        }
        else if (Stage == LoginScreenStage.CreateCharacter)
        {
            if (ch == '\b')
            {
                if (CharacterNameInput.Length > 0)
                    CharacterNameInput = CharacterNameInput[..^1];
            }
            else if (!char.IsControl(ch) && CharacterNameInput.Length < 20 && IsAllowedNameChar(ch))
            {
                CharacterNameInput += ch;
            }
        }
    }

    public void UpdateInput(
        KeyboardState kb,
        KeyboardState prevKb,
        MouseState mouse,
        MouseState prevMouse,
        double nowSec,
        ImmutableWorldContent content,
        int viewportW,
        int viewportH,
        Action<LoginAuthSubmission> onSubmitAuth,
        Action<CreateCharacterIntentPacket> onCreateCharacter,
        Action<string> onDeleteCharacter,
        Action<string> onSelectCharacter,
        Action onLogout)
    {
        ComputeLayout(viewportW, viewportH);

        if (IsBusy)
            return;

        var leftClick = mouse.LeftButton == ButtonState.Pressed && prevMouse.LeftButton == ButtonState.Released;

        switch (Stage)
        {
            case LoginScreenStage.AuthForm:
                HandleAuthFormInput(kb, prevKb, mouse, leftClick, onSubmitAuth);
                break;

            case LoginScreenStage.CharacterSelect:
                HandleCharacterSelectInput(kb, prevKb, mouse, leftClick, nowSec, content, onDeleteCharacter, onSelectCharacter, onLogout);
                break;

            case LoginScreenStage.CreateCharacter:
                HandleCreateCharacterInput(kb, prevKb, mouse, leftClick, content, onCreateCharacter);
                break;
        }
    }

    private void HandleAuthFormInput(
        KeyboardState kb,
        KeyboardState prevKb,
        MouseState mouse,
        bool leftClick,
        Action<LoginAuthSubmission> onSubmitAuth)
    {
        if (IsNewKeyPress(kb, prevKb, Keys.Tab))
        {
            _focusedAuthField = _focusedAuthField switch
            {
                AuthField.Login => AuthField.Password,
                AuthField.Password => IsRegisterMode ? AuthField.ConfirmPassword : AuthField.Server,
                AuthField.ConfirmPassword => AuthField.Server,
                _ => AuthField.Login
            };
        }

        if (leftClick)
        {
            if (_tabLoginRect.Contains(mouse.X, mouse.Y))
            {
                IsRegisterMode = false;
                if (_focusedAuthField == AuthField.ConfirmPassword)
                    _focusedAuthField = AuthField.Password;
                StatusIsError = false;
                StatusMessage = "Digite seu usuario e senha para entrar.";
                return;
            }
            if (_tabRegisterRect.Contains(mouse.X, mouse.Y))
            {
                IsRegisterMode = true;
                StatusIsError = false;
                StatusMessage = "Crie um usuario (min. 3 letras) e senha (min. 3 caracteres).";
                return;
            }
            if (_fieldLoginRect.Contains(mouse.X, mouse.Y))
            {
                _focusedAuthField = AuthField.Login;
                return;
            }
            if (_fieldPasswordRect.Contains(mouse.X, mouse.Y))
            {
                _focusedAuthField = AuthField.Password;
                return;
            }
            if (IsRegisterMode && _fieldConfirmRect.Contains(mouse.X, mouse.Y))
            {
                _focusedAuthField = AuthField.ConfirmPassword;
                return;
            }
            if (_fieldServerRect.Contains(mouse.X, mouse.Y))
            {
                _focusedAuthField = AuthField.Server;
                return;
            }
            if (_submitAuthBtnRect.Contains(mouse.X, mouse.Y))
            {
                TrySubmitAuth(onSubmitAuth);
                return;
            }
        }

        if (IsNewKeyPress(kb, prevKb, Keys.Enter))
            TrySubmitAuth(onSubmitAuth);
    }

    private void TrySubmitAuth(Action<LoginAuthSubmission> onSubmitAuth)
    {
        var login = LoginInput.Trim();
        if (login.Length < 3)
        {
            SetError("Usuario deve ter pelo menos 3 caracteres.");
            _focusedAuthField = AuthField.Login;
            return;
        }
        if (PasswordInput.Length < 3)
        {
            SetError("Senha deve ter pelo menos 3 caracteres.");
            _focusedAuthField = AuthField.Password;
            return;
        }
        if (IsRegisterMode && PasswordInput != ConfirmPasswordInput)
        {
            SetError("As senhas nao conferem.");
            _focusedAuthField = AuthField.ConfirmPassword;
            return;
        }
        if (!TryParseServerAddress(ServerAddressInput, out var host, out var port))
        {
            SetError("Endereco de servidor invalido. Use host:porta (ex.: 127.0.0.1:7171).");
            _focusedAuthField = AuthField.Server;
            return;
        }

        SetBusy(IsRegisterMode ? "Criando conta e conectando..." : "Autenticando conta...");
        onSubmitAuth(new LoginAuthSubmission(host, port, login, PasswordInput, IsRegisterMode));
    }

    private void HandleCharacterSelectInput(
        KeyboardState kb,
        KeyboardState prevKb,
        MouseState mouse,
        bool leftClick,
        double nowSec,
        ImmutableWorldContent content,
        Action<string> onDeleteCharacter,
        Action<string> onSelectCharacter,
        Action onLogout)
    {
        if (Characters.Count > 0)
        {
            if (IsNewKeyPress(kb, prevKb, Keys.Up))
            {
                SelectedCharacterIndex = (SelectedCharacterIndex - 1 + Characters.Count) % Characters.Count;
                _pendingDeleteCharacterId = null;
            }
            if (IsNewKeyPress(kb, prevKb, Keys.Down))
            {
                SelectedCharacterIndex = (SelectedCharacterIndex + 1) % Characters.Count;
                _pendingDeleteCharacterId = null;
            }
        }

        if (IsNewKeyPress(kb, prevKb, Keys.Enter) && Characters.Count > 0)
        {
            var chosen = Characters[Math.Clamp(SelectedCharacterIndex, 0, Characters.Count - 1)];
            SetBusy($"Entrando no mundo com {chosen.Name}...");
            onSelectCharacter(chosen.CharacterId);
            return;
        }

        if (!leftClick)
            return;

        for (var i = 0; i < _charRowRects.Count && i < Characters.Count; i++)
        {
            if (_charRowRects[i].Contains(mouse.X, mouse.Y))
            {
                var isDoubleClick = _lastClickedCharIdx == i && (nowSec - _lastCharClickSec) < 0.40;
                SelectedCharacterIndex = i;
                _pendingDeleteCharacterId = null;
                _lastClickedCharIdx = i;
                _lastCharClickSec = nowSec;
                if (isDoubleClick)
                {
                    var chosen = Characters[i];
                    SetBusy($"Entrando no mundo com {chosen.Name}...");
                    onSelectCharacter(chosen.CharacterId);
                }
                return;
            }
        }

        if (_enterWorldBtnRect.Contains(mouse.X, mouse.Y) && Characters.Count > 0)
        {
            var chosen = Characters[Math.Clamp(SelectedCharacterIndex, 0, Characters.Count - 1)];
            SetBusy($"Entrando no mundo com {chosen.Name}...");
            onSelectCharacter(chosen.CharacterId);
            return;
        }

        if (_openCreateCharBtnRect.Contains(mouse.X, mouse.Y))
        {
            EnsureCreationIndicesValid(content);
            CharacterNameInput = string.Empty;
            _pendingDeleteCharacterId = null;
            Stage = LoginScreenStage.CreateCharacter;
            StatusIsError = false;
            StatusMessage = "Escolha o nome, vocacao e fontes de poder do novo personagem.";
            return;
        }

        if (_deleteCharBtnRect.Contains(mouse.X, mouse.Y) && Characters.Count > 0)
        {
            var chosen = Characters[Math.Clamp(SelectedCharacterIndex, 0, Characters.Count - 1)];
            if (string.Equals(_pendingDeleteCharacterId, chosen.CharacterId, StringComparison.Ordinal))
            {
                _pendingDeleteCharacterId = null;
                SetBusy($"Excluindo personagem {chosen.Name}...");
                onDeleteCharacter(chosen.CharacterId);
            }
            else
            {
                _pendingDeleteCharacterId = chosen.CharacterId;
                StatusIsError = true;
                StatusMessage = $"Clique novamente em CONFIRMAR para excluir {chosen.Name}!";
            }
            return;
        }

        if (_logoutBtnRect.Contains(mouse.X, mouse.Y))
        {
            _pendingDeleteCharacterId = null;
            onLogout();
        }
    }

    private void HandleCreateCharacterInput(
        KeyboardState kb,
        KeyboardState prevKb,
        MouseState mouse,
        bool leftClick,
        ImmutableWorldContent content,
        Action<CreateCharacterIntentPacket> onCreateCharacter)
    {
        EnsureCreationIndicesValid(content);
        var vocations = GetOrderedVocations(content);
        var sources = GetOrderedSources(content);

        if (leftClick)
        {
            if (_vocPrevRect.Contains(mouse.X, mouse.Y) && vocations.Count > 0)
            {
                _vocationIndex = (_vocationIndex - 1 + vocations.Count) % vocations.Count;
                return;
            }
            if (_vocNextRect.Contains(mouse.X, mouse.Y) && vocations.Count > 0)
            {
                _vocationIndex = (_vocationIndex + 1) % vocations.Count;
                return;
            }
            if (_src1PrevRect.Contains(mouse.X, mouse.Y) && sources.Count > 0)
            {
                _primarySourceIndex = (_primarySourceIndex - 1 + sources.Count) % sources.Count;
                EnsureDistinctSources(sources.Count);
                return;
            }
            if (_src1NextRect.Contains(mouse.X, mouse.Y) && sources.Count > 0)
            {
                _primarySourceIndex = (_primarySourceIndex + 1) % sources.Count;
                EnsureDistinctSources(sources.Count);
                return;
            }
            if (_src2PrevRect.Contains(mouse.X, mouse.Y) && sources.Count > 1)
            {
                _secondarySourceIndex = (_secondarySourceIndex - 1 + sources.Count) % sources.Count;
                if (_secondarySourceIndex == _primarySourceIndex)
                    _secondarySourceIndex = (_secondarySourceIndex - 1 + sources.Count) % sources.Count;
                return;
            }
            if (_src2NextRect.Contains(mouse.X, mouse.Y) && sources.Count > 1)
            {
                _secondarySourceIndex = (_secondarySourceIndex + 1) % sources.Count;
                if (_secondarySourceIndex == _primarySourceIndex)
                    _secondarySourceIndex = (_secondarySourceIndex + 1) % sources.Count;
                return;
            }
            if (_createCharBackRect.Contains(mouse.X, mouse.Y))
            {
                Stage = LoginScreenStage.CharacterSelect;
                StatusIsError = false;
                StatusMessage = "Selecione um personagem para entrar.";
                return;
            }
            if (_createCharSubmitRect.Contains(mouse.X, mouse.Y))
            {
                TrySubmitCreateCharacter(vocations, sources, onCreateCharacter);
                return;
            }
        }

        if (IsNewKeyPress(kb, prevKb, Keys.Enter))
            TrySubmitCreateCharacter(vocations, sources, onCreateCharacter);
    }

    private void TrySubmitCreateCharacter(
        IReadOnlyList<VocationDefinition> vocations,
        IReadOnlyList<PowerSourceDefinition> sources,
        Action<CreateCharacterIntentPacket> onCreateCharacter)
    {
        var name = CharacterNameInput.Trim();
        if (name.Length < 3 || name.Length > 20)
        {
            SetError("Nome do personagem deve ter entre 3 e 20 caracteres.");
            return;
        }

        var vocId = vocations.Count > 0 ? vocations[_vocationIndex % vocations.Count].Id : "guerreiro";
        var src1 = sources.Count > 0 ? sources[_primarySourceIndex % sources.Count].Id : "breath_cadence";
        var src2 = sources.Count > 1 ? sources[_secondarySourceIndex % sources.Count].Id : "umbral_vessel";
        if (src1 == src2 && sources.Count > 1)
            src2 = sources[(_primarySourceIndex + 1) % sources.Count].Id;

        SetBusy($"Criando personagem '{name}'...");
        onCreateCharacter(new CreateCharacterIntentPacket(name, src1, src2, vocId));
    }

    public void Draw(
        SpriteBatch sb,
        TibiaMiniFont font,
        GpuSpriteCache sprites,
        ImmutableWorldContent content,
        int viewportW,
        int viewportH)
    {
        ComputeLayout(viewportW, viewportH);
        var mouse = Mouse.GetState();

        var cx = viewportW / 2;
        var cy = viewportH / 2;
        var panelW = 560;
        var panelH = 470;
        var px = cx - (panelW / 2);
        var py = cy - (panelH / 2);

        DrawPanel(sb, sprites, px, py, panelW, panelH, new Color(24, 27, 36), new Color(196, 158, 82));

        var title = "SLOPIA";
        var titleW = font.MeasureWidth(title, 3);
        font.DrawOutlined(sb, title, cx - (titleW / 2), py + 16, new Color(255, 224, 132), scale: 3);

        var sub = "MMORPG 2D TEMPO REAL | [ESC] Configuracoes";
        var subW = font.MeasureWidth(sub, 1);
        font.DrawOutlined(sb, sub, cx - (subW / 2), py + 48, new Color(175, 190, 215), scale: 1);

        switch (Stage)
        {
            case LoginScreenStage.AuthForm:
                DrawAuthForm(sb, font, sprites, mouse);
                break;

            case LoginScreenStage.CharacterSelect:
                DrawCharacterSelect(sb, font, sprites, content, mouse, px, py, panelW);
                break;

            case LoginScreenStage.CreateCharacter:
                DrawCreateCharacter(sb, font, sprites, content, mouse);
                break;
        }

        // Rodapé de status / erro
        var msgColor = StatusIsError ? new Color(255, 110, 110) : new Color(135, 238, 165);
        var clippedMsg = StatusMessage.Length > 74 ? StatusMessage[..74] : StatusMessage;
        var msgW = font.MeasureWidth(clippedMsg, 1);
        font.DrawOutlined(sb, clippedMsg, cx - (msgW / 2), py + panelH - 26, msgColor, scale: 1);
    }

    private void DrawAuthForm(SpriteBatch sb, TibiaMiniFont font, GpuSpriteCache sprites, MouseState mouse)
    {
        DrawTabButton(sb, font, sprites, _tabLoginRect, "ENTRAR", !IsRegisterMode, mouse);
        DrawTabButton(sb, font, sprites, _tabRegisterRect, "CRIAR CONTA", IsRegisterMode, mouse);

        DrawTextField(sb, font, sprites, _fieldLoginRect, "USUARIO (LOGIN)", LoginInput, _focusedAuthField == AuthField.Login, masked: false);
        DrawTextField(sb, font, sprites, _fieldPasswordRect, "SENHA", PasswordInput, _focusedAuthField == AuthField.Password, masked: true);

        if (IsRegisterMode)
            DrawTextField(sb, font, sprites, _fieldConfirmRect, "CONFIRMAR SENHA", ConfirmPasswordInput, _focusedAuthField == AuthField.ConfirmPassword, masked: true);

        DrawTextField(sb, font, sprites, _fieldServerRect, "SERVIDOR (HOST:PORTA)", ServerAddressInput, _focusedAuthField == AuthField.Server, masked: false);

        var btnLabel = IsBusy ? "AGUARDE..." : (IsRegisterMode ? "CRIAR CONTA E ENTRAR" : "ENTRAR NA CONTA");
        DrawActionButton(sb, font, sprites, _submitAuthBtnRect, btnLabel, primary: true, disabled: IsBusy, mouse);
    }

    private void DrawCharacterSelect(
        SpriteBatch sb,
        TibiaMiniFont font,
        GpuSpriteCache sprites,
        ImmutableWorldContent content,
        MouseState mouse,
        int px,
        int py,
        int panelW)
    {
        font.DrawOutlined(sb, $"CONTA: {LoginInput.Trim()} ({Characters.Count} personagens)", px + 30, py + 72, new Color(235, 204, 128), scale: 1);

        var listX = px + 30;
        var listY = py + 94;
        var listW = panelW - 60;
        var listH = 228;
        DrawPanel(sb, sprites, listX, listY, listW, listH, new Color(18, 20, 28), new Color(92, 98, 118));

        if (Characters.Count == 0)
        {
            var emptyMsg = "Nenhum personagem criado ainda.";
            var ew = font.MeasureWidth(emptyMsg, 2);
            font.DrawOutlined(sb, emptyMsg, listX + ((listW - ew) / 2), listY + 94, new Color(165, 175, 195), scale: 2);
        }
        else
        {
            for (var i = 0; i < _charRowRects.Count && i < Characters.Count; i++)
            {
                var c = Characters[i];
                var r = _charRowRects[i];
                var selected = i == SelectedCharacterIndex;
                var hovered = r.Contains(mouse.X, mouse.Y);

                var bg = selected
                    ? new Color(56, 72, 54)
                    : (hovered ? new Color(42, 48, 64) : new Color(28, 31, 42));
                var border = selected ? new Color(125, 240, 155) : new Color(78, 84, 102);
                DrawPanel(sb, sprites, r.X, r.Y, r.Width, r.Height, bg, border);

                var vocName = ResolveVocationName(content, c.VocationId);
                var src1Name = ResolveSourceName(content, c.PrimarySourceId);
                var src2Name = ResolveSourceName(content, c.SecondarySourceId);
                font.DrawOutlined(sb, $"{c.Name}  (Nv.{c.Level} - {vocName})", r.X + 10, r.Y + 6, selected ? new Color(255, 236, 155) : Color.White, scale: 1);
                var detail = $"{src1Name} + {src2Name}";
                if (detail.Length > 58) detail = detail[..58];
                font.DrawOutlined(sb, detail, r.X + 10, r.Y + 22, new Color(170, 195, 220), scale: 1);
            }
        }

        DrawActionButton(sb, font, sprites, _enterWorldBtnRect, "ENTRAR NO MUNDO", primary: true, disabled: IsBusy || Characters.Count == 0, mouse);
        DrawActionButton(sb, font, sprites, _openCreateCharBtnRect, "+ CRIAR", primary: false, disabled: IsBusy, mouse);
        var selectedCharId = Characters.Count > 0 ? Characters[Math.Clamp(SelectedCharacterIndex, 0, Characters.Count - 1)].CharacterId : null;
        var confirmingDelete = selectedCharId is not null && string.Equals(_pendingDeleteCharacterId, selectedCharId, StringComparison.Ordinal);
        DrawActionButton(sb, font, sprites, _deleteCharBtnRect, confirmingDelete ? "CONFIRMAR?" : "EXCLUIR", primary: false, disabled: IsBusy || Characters.Count == 0, mouse, danger: true);
        DrawActionButton(sb, font, sprites, _logoutBtnRect, "SAIR", primary: false, disabled: IsBusy, mouse);
    }

    private void DrawCreateCharacter(
        SpriteBatch sb,
        TibiaMiniFont font,
        GpuSpriteCache sprites,
        ImmutableWorldContent content,
        MouseState mouse)
    {
        EnsureCreationIndicesValid(content);
        var vocations = GetOrderedVocations(content);
        var sources = GetOrderedSources(content);

        DrawTextField(sb, font, sprites, _charNameFieldRect, "NOME DO PERSONAGEM (3-20 CARACTERES)", CharacterNameInput, focused: true, masked: false);

        var vocLabel = vocations.Count > 0 ? ResolveVocationName(content, vocations[_vocationIndex % vocations.Count].Id) : "Guerreiro";
        var src1Label = sources.Count > 0 ? ResolveSourceName(content, sources[_primarySourceIndex % sources.Count].Id) : "Cadencia";
        var src2Label = sources.Count > 1 ? ResolveSourceName(content, sources[_secondarySourceIndex % sources.Count].Id) : "Umbral";

        DrawCycleSelector(sb, font, sprites, "VOCACAO", vocLabel, _vocPrevRect, _vocNextRect, mouse);
        DrawCycleSelector(sb, font, sprites, "FONTE DE PODER PRIMARIA", src1Label, _src1PrevRect, _src1NextRect, mouse);
        DrawCycleSelector(sb, font, sprites, "FONTE DE PODER SECUNDARIA", src2Label, _src2PrevRect, _src2NextRect, mouse);

        DrawActionButton(sb, font, sprites, _createCharSubmitRect, IsBusy ? "CRIANDO..." : "CRIAR PERSONAGEM", primary: true, disabled: IsBusy, mouse);
        DrawActionButton(sb, font, sprites, _createCharBackRect, "VOLTAR", primary: false, disabled: IsBusy, mouse);
    }

    private void ComputeLayout(int viewportW, int viewportH)
    {
        var cx = viewportW / 2;
        var cy = viewportH / 2;
        var panelW = 560;
        var panelH = 470;
        var px = cx - (panelW / 2);
        var py = cy - (panelH / 2);
        var innerX = px + 36;
        var innerW = panelW - 72;

        // AuthForm
        var tabW = (innerW - 12) / 2;
        _tabLoginRect = new Rectangle(innerX, py + 76, tabW, 34);
        _tabRegisterRect = new Rectangle(innerX + tabW + 12, py + 76, tabW, 34);

        _fieldLoginRect = new Rectangle(innerX, py + 136, innerW, 34);
        _fieldPasswordRect = new Rectangle(innerX, py + 198, innerW, 34);
        _fieldConfirmRect = new Rectangle(innerX, py + 260, innerW, 34);
        _fieldServerRect = new Rectangle(innerX, IsRegisterMode ? py + 322 : py + 260, innerW, 34);
        _submitAuthBtnRect = new Rectangle(innerX, py + 380, innerW, 42);

        // CharacterSelect
        _charRowRects.Clear();
        var listX = px + 36;
        var listY = py + 100;
        var listW = panelW - 72;
        for (var i = 0; i < Math.Min(5, Characters.Count); i++)
            _charRowRects.Add(new Rectangle(listX, listY + (i * 44), listW, 40));

        _enterWorldBtnRect = new Rectangle(innerX, py + 334, innerW, 40);
        const int btnGap = 10;
        var createW = 166;
        var deleteW = 176;
        var logoutW = innerW - createW - deleteW - (btnGap * 2);
        _openCreateCharBtnRect = new Rectangle(innerX, py + 384, createW, 38);
        _deleteCharBtnRect = new Rectangle(innerX + createW + btnGap, py + 384, deleteW, 38);
        _logoutBtnRect = new Rectangle(innerX + createW + deleteW + (btnGap * 2), py + 384, logoutW, 38);

        // CreateCharacter
        _charNameFieldRect = new Rectangle(innerX, py + 96, innerW, 34);

        const int arrowW = 42;
        _vocPrevRect = new Rectangle(innerX, py + 162, arrowW, 34);
        _vocNextRect = new Rectangle(innerX + innerW - arrowW, py + 162, arrowW, 34);

        _src1PrevRect = new Rectangle(innerX, py + 226, arrowW, 34);
        _src1NextRect = new Rectangle(innerX + innerW - arrowW, py + 226, arrowW, 34);

        _src2PrevRect = new Rectangle(innerX, py + 290, arrowW, 34);
        _src2NextRect = new Rectangle(innerX + innerW - arrowW, py + 290, arrowW, 34);

        _createCharSubmitRect = new Rectangle(innerX, py + 348, innerW, 40);
        _createCharBackRect = new Rectangle(innerX, py + 396, innerW, 34);
    }

    private void BackspaceAuthField()
    {
        switch (_focusedAuthField)
        {
            case AuthField.Login when LoginInput.Length > 0:
                LoginInput = LoginInput[..^1];
                break;
            case AuthField.Password when PasswordInput.Length > 0:
                PasswordInput = PasswordInput[..^1];
                break;
            case AuthField.ConfirmPassword when ConfirmPasswordInput.Length > 0:
                ConfirmPasswordInput = ConfirmPasswordInput[..^1];
                break;
            case AuthField.Server when ServerAddressInput.Length > 0:
                ServerAddressInput = ServerAddressInput[..^1];
                break;
        }
    }

    private void AppendAuthField(char ch)
    {
        switch (_focusedAuthField)
        {
            case AuthField.Login when LoginInput.Length < 24 && !char.IsWhiteSpace(ch):
                LoginInput += ch;
                break;
            case AuthField.Password when PasswordInput.Length < 32:
                PasswordInput += ch;
                break;
            case AuthField.ConfirmPassword when ConfirmPasswordInput.Length < 32:
                ConfirmPasswordInput += ch;
                break;
            case AuthField.Server when ServerAddressInput.Length < 48 && !char.IsWhiteSpace(ch):
                ServerAddressInput += ch;
                break;
        }
    }

    private void EnsureCreationIndicesValid(ImmutableWorldContent content)
    {
        var vocCount = content.Vocations.Count;
        var srcCount = content.PowerSources.Count;
        if (vocCount > 0)
            _vocationIndex = ((_vocationIndex % vocCount) + vocCount) % vocCount;
        if (srcCount > 0)
        {
            _primarySourceIndex = ((_primarySourceIndex % srcCount) + srcCount) % srcCount;
            _secondarySourceIndex = ((_secondarySourceIndex % srcCount) + srcCount) % srcCount;
            EnsureDistinctSources(srcCount);
        }
    }

    private void EnsureDistinctSources(int srcCount)
    {
        if (srcCount > 1 && _secondarySourceIndex == _primarySourceIndex)
            _secondarySourceIndex = (_primarySourceIndex + 1) % srcCount;
    }

    private static List<VocationDefinition> GetOrderedVocations(ImmutableWorldContent content) =>
        content.Vocations.Values.OrderBy(v => v.Id, StringComparer.Ordinal).ToList();

    private static List<PowerSourceDefinition> GetOrderedSources(ImmutableWorldContent content) =>
        content.PowerSources.Values.OrderBy(s => s.Id, StringComparer.Ordinal).ToList();

    private static string ResolveVocationName(ImmutableWorldContent content, string vocId) =>
        content.Vocations.TryGetValue(vocId, out var voc) ? content.Glossary.Resolve(voc.NameKey) : vocId;

    private static string ResolveSourceName(ImmutableWorldContent content, string sourceId) =>
        content.PowerSources.TryGetValue(sourceId, out var src) ? content.Glossary.Resolve(src.NameKey) : sourceId;

    public static bool TryParseServerAddress(string raw, out string host, out int port)
    {
        host = "127.0.0.1";
        port = 7171;
        var trimmed = raw.Trim();
        if (string.IsNullOrEmpty(trimmed))
            return false;

        var sep = trimmed.LastIndexOf(':');
        if (sep < 0)
        {
            host = trimmed;
            return true;
        }

        host = trimmed[..sep].Trim();
        if (string.IsNullOrEmpty(host))
            return false;

        return int.TryParse(trimmed[(sep + 1)..], out port) && port is > 0 and <= 65535;
    }

    private static string TranslateAuthError(string code) => code switch
    {
        "auth.invalid_credentials" => "Usuario ou senha invalidos (min. 3 caracteres).",
        "auth.login_already_exists" => "Este usuario ja existe. Escolha outro ou entre na aba ENTRAR.",
        "auth.invalid_character_name" => "Nome de personagem invalido (use 3 a 20 caracteres).",
        "auth.character_name_taken" => "Ja existe um personagem com esse nome. Escolha outro.",
        "auth.character_already_online" => "Este personagem ja esta conectado no servidor.",
        "auth.character_not_found" => "Personagem nao encontrado nesta conta.",
        _ => $"Erro de autenticacao: {code}"
    };

    private static bool IsAllowedNameChar(char ch) =>
        char.IsLetterOrDigit(ch) || ch is ' ' or '_' or '-';

    private static bool IsNewKeyPress(KeyboardState kb, KeyboardState prevKb, Keys key) =>
        kb.IsKeyDown(key) && !prevKb.IsKeyDown(key);

    private static void DrawTabButton(
        SpriteBatch sb, TibiaMiniFont font, GpuSpriteCache sprites, Rectangle rect, string label, bool active, MouseState mouse)
    {
        var hovered = rect.Contains(mouse.X, mouse.Y);
        var bg = active ? new Color(70, 58, 32) : (hovered ? new Color(46, 52, 68) : new Color(32, 36, 48));
        var border = active ? new Color(240, 202, 110) : new Color(92, 98, 118);
        DrawPanel(sb, sprites, rect.X, rect.Y, rect.Width, rect.Height, bg, border);
        var tw = font.MeasureWidth(label, 2);
        font.DrawOutlined(sb, label, rect.X + ((rect.Width - tw) / 2), rect.Y + 10, active ? new Color(255, 232, 150) : Color.White, scale: 2);
    }

    private static void DrawTextField(
        SpriteBatch sb, TibiaMiniFont font, GpuSpriteCache sprites, Rectangle rect, string label, string value, bool focused, bool masked)
    {
        font.DrawOutlined(sb, label, rect.X, rect.Y - 16, focused ? new Color(255, 224, 132) : new Color(185, 195, 215), scale: 1);
        var bg = focused ? new Color(34, 40, 56) : new Color(20, 23, 32);
        var border = focused ? new Color(242, 204, 112) : new Color(88, 94, 112);
        DrawPanel(sb, sprites, rect.X, rect.Y, rect.Width, rect.Height, bg, border);

        var shown = masked ? new string('*', value.Length) : value;
        if (focused)
            shown += "_";
        if (shown.Length > 36)
            shown = shown[^36..];
        font.DrawOutlined(sb, shown, rect.X + 10, rect.Y + 10, Color.White, scale: 2);
    }

    private static void DrawCycleSelector(
        SpriteBatch sb,
        TibiaMiniFont font,
        GpuSpriteCache sprites,
        string label,
        string valueText,
        Rectangle prevRect,
        Rectangle nextRect,
        MouseState mouse)
    {
        font.DrawOutlined(sb, label, prevRect.X, prevRect.Y - 16, new Color(210, 218, 235), scale: 1);

        var midX = prevRect.Right + 6;
        var midW = Math.Max(40, nextRect.Left - midX - 6);
        DrawPanel(sb, sprites, midX, prevRect.Y, midW, prevRect.Height, new Color(22, 25, 34), new Color(98, 106, 126));

        var clipped = valueText.Length > 28 ? valueText[..28] : valueText;
        var vw = font.MeasureWidth(clipped, 2);
        font.DrawOutlined(sb, clipped, midX + ((midW - vw) / 2), prevRect.Y + 10, new Color(255, 232, 150), scale: 2);

        DrawArrowButton(sb, font, sprites, prevRect, "<", mouse);
        DrawArrowButton(sb, font, sprites, nextRect, ">", mouse);
    }

    private static void DrawArrowButton(
        SpriteBatch sb, TibiaMiniFont font, GpuSpriteCache sprites, Rectangle rect, string arrow, MouseState mouse)
    {
        var hover = rect.Contains(mouse.X, mouse.Y);
        DrawPanel(sb, sprites, rect.X, rect.Y, rect.Width, rect.Height,
            hover ? new Color(64, 70, 92) : new Color(38, 42, 56),
            hover ? new Color(240, 205, 118) : new Color(112, 120, 142));
        var aw = font.MeasureWidth(arrow, 2);
        font.DrawOutlined(sb, arrow, rect.X + ((rect.Width - aw) / 2), rect.Y + 10, Color.White, scale: 2);
    }

    private static void DrawActionButton(
        SpriteBatch sb,
        TibiaMiniFont font,
        GpuSpriteCache sprites,
        Rectangle rect,
        string label,
        bool primary,
        bool disabled,
        MouseState mouse,
        bool danger = false)
    {
        var hovered = !disabled && rect.Contains(mouse.X, mouse.Y);
        var bg = disabled
            ? new Color(30, 32, 40)
            : danger
                ? (hovered ? new Color(132, 42, 48) : new Color(92, 32, 38))
                : primary
                    ? (hovered ? new Color(56, 118, 72) : new Color(40, 92, 56))
                    : (hovered ? new Color(56, 62, 82) : new Color(38, 42, 56));
        var border = disabled
            ? new Color(68, 72, 84)
            : danger
                ? new Color(235, 110, 110)
                : primary
                    ? new Color(125, 240, 155)
                    : (hovered ? new Color(235, 200, 115) : new Color(108, 116, 136));
        var textColor = disabled ? new Color(115, 122, 138) : (danger ? new Color(255, 205, 205) : Color.White);

        DrawPanel(sb, sprites, rect.X, rect.Y, rect.Width, rect.Height, bg, border);
        var tw = font.MeasureWidth(label, 2);
        font.DrawOutlined(sb, label, rect.X + ((rect.Width - tw) / 2), rect.Y + ((rect.Height - 14) / 2), textColor, scale: 2);
    }

    private static void DrawPanel(SpriteBatch sb, GpuSpriteCache sprites, int x, int y, int w, int h, Color fill, Color border)
    {
        var rect = new Rectangle(x, y, w, h);
        var lum = (fill.R + fill.G + fill.B) / 3;
        if (lum < 24)
            TibiaUiTheme.DrawSunkenBox(sb, sprites, rect, new Color(34, 34, 34));
        else
            TibiaUiTheme.DrawRaisedPanel(sb, sprites, rect, lum < 38 ? TibiaUiTheme.PanelBg : fill);
        if (border.R > 180 || border.G > 195 || border.B > 195)
            TibiaUiTheme.DrawInnerOutline(sb, sprites, new Rectangle(x + 1, y + 1, Math.Max(1, w - 2), Math.Max(1, h - 2)), border * 0.65f);
    }
}
