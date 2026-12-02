namespace nulmviewer.Lumen;

/// <summary>表示リスト上の 1 オブジェクト。</summary>
public sealed class DisplayObject
{
    public int CharacterId;
    public int Depth;
    public int ClipDepth;
    public int NameId;
    public int Blend = 1;
    public Matrix2D Matrix = Matrix2D.Identity;
    public ColorXf Color = ColorXf.Identity;
    public SpriteInstance? Sprite;

    public DisplayObject Clone() => (DisplayObject)MemberwiseClone();
}

/// <summary>DefineSprite の実行時インスタンス (MovieClip 相当)。</summary>
public sealed class SpriteInstance
{
    public SpriteDef Def { get; }
    public LmbFile File { get; }
    public SortedDictionary<int, DisplayObject> List { get; } = new();
    public int CurrentFrame { get; private set; } = -1;
    public bool Playing = true;
    internal bool JustCreated;
    private readonly Player player;

    public SpriteInstance(Player player, SpriteDef def)
    {
        this.player = player;
        Def = def;
        File = player.File;
    }

    internal void Init()
    {
        JustCreated = true;
        if (Def.FrameCount == 0) return;
        ApplyFrame(Def.Frames[0], List, true);
        CurrentFrame = 0;
        RunActions(0, 0);
    }

    /// <summary>1 フレーム進める (再生中なら)。子スプライトも進める。</summary>
    internal void Tick()
    {
        if (JustCreated) { JustCreated = false; TickChildren(); return; }
        if (Playing && Def.FrameCount > 1)
        {
            int next = CurrentFrame + 1;
            if (next >= Def.FrameCount) GotoInternal(0);
            else
            {
                ApplyFrame(Def.Frames[next], List, true);
                CurrentFrame = next;
            }
            RunActions(CurrentFrame, 0);
        }
        TickChildren();
    }

    private void TickChildren()
    {
        foreach (var o in List.Values.ToArray())
            o.Sprite?.Tick();
    }

    // 再生状態を先に決めてから移動する。移動先フレームのスクリプト (stop() / play()) が
    // 後から実行されて状態を上書きできるようにするため (Flash の gotoAndPlay と同じ順序)。
    public void GotoAndPlay(int frame) { Playing = true; Goto(frame); }
    public void GotoAndStop(int frame) { Playing = false; Goto(frame); }

    public void Goto(int frame)
    {
        GotoInternal(frame);
        RunActions(CurrentFrame, 0);
    }

    /// <summary>
    /// 指定フレームへジャンプ。フレーム差分はシーケンシャル再生前提なので、
    /// 直前の Keyframe (ラベル位置のスナップショット) か先頭から再構築する。
    /// </summary>
    private void GotoInternal(int frame)
    {
        if (Def.FrameCount == 0) return;
        frame = Math.Clamp(frame, 0, Def.FrameCount - 1);
        if (frame == CurrentFrame) return;
        if (frame == CurrentFrame + 1)
        {
            ApplyFrame(Def.Frames[frame], List, true);
            CurrentFrame = frame;
            return;
        }

        var state = new SortedDictionary<int, DisplayObject>();
        int start = 0;
        foreach (var (kfId, kf) in Def.Keyframes)
        {
            if (kfId > frame) break;
            start = kfId;
        }
        if (start > 0 && Def.Keyframes.TryGetValue(start, out var key))
            ApplyFrame(key, state, false);
        else
        {
            start = 0;
            ApplyFrame(Def.Frames[0], state, false);
        }
        for (int i = start + 1; i <= frame; i++) ApplyFrame(Def.Frames[i], state, false);

        // 同じ深度・同じキャラクタのオブジェクトはインスタンスを引き継ぐ
        foreach (var (depth, o) in state)
        {
            if (List.TryGetValue(depth, out var old) && old.CharacterId == o.CharacterId && old.Sprite != null)
                o.Sprite = old.Sprite;
            else if (File.Characters.TryGetValue(o.CharacterId, out var c) && c is SpriteDef sd)
            {
                o.Sprite = new SpriteInstance(player, sd);
                o.Sprite.Init();
            }
        }
        List.Clear();
        foreach (var kv in state) List[kv.Key] = kv.Value;
        CurrentFrame = frame;
    }

    private void ApplyFrame(FrameDef f, SortedDictionary<int, DisplayObject> list, bool live)
    {
        foreach (var cmd in f.Commands)
        {
            switch (cmd)
            {
                case PlaceObjectCmd p:
                    Place(p, list, live);
                    break;
                case RemoveObjectCmd r:
                    list.Remove(r.Depth);
                    break;
            }
        }
    }

    private void Place(PlaceObjectCmd p, SortedDictionary<int, DisplayObject> list, bool live)
    {
        list.TryGetValue(p.Depth, out var o);
        if (p.Mode == 1 || p.Mode == 3 || o == null)
        {
            if (p.Mode == 2 && o == null) return;
            bool keep = o != null && o.CharacterId == p.CharacterId && p.Mode != 1;
            if (!keep)
            {
                var n = new DisplayObject { CharacterId = p.CharacterId, Depth = p.Depth };
                if (o != null && p.Mode == 3)
                {
                    n.Matrix = o.Matrix; n.Color = o.Color; n.Blend = o.Blend; n.ClipDepth = o.ClipDepth;
                }
                if (live && File.Characters.TryGetValue(p.CharacterId, out var c) && c is SpriteDef sd)
                {
                    n.Sprite = new SpriteInstance(player, sd);
                    n.Sprite.Init();
                }
                o = n;
                list[p.Depth] = o;
            }
            o!.ClipDepth = p.ClipDepth;
            o.NameId = p.NameId;
        }

        if (p.PositionId >= 0)
        {
            if (p.UsePositionTable)
            {
                if (p.PositionId < File.Positions.Count)
                {
                    var (x, y) = File.Positions[p.PositionId];
                    o.Matrix = Matrix2D.Translate(x, y);
                }
            }
            else if (p.PositionId < File.Transforms.Count)
                o.Matrix = File.Transforms[p.PositionId];
        }
        if (p.ColorMultId >= 0 && p.ColorMultId < File.Colors.Count)
        {
            var m = File.Colors[p.ColorMultId];
            var a = p.ColorAddId >= 0 && p.ColorAddId < File.Colors.Count ? File.Colors[p.ColorAddId] : default;
            o.Color = new ColorXf(m.R / 256f, m.G / 256f, m.B / 256f, m.A / 256f,
                                  a.R / 256f, a.G / 256f, a.B / 256f, a.A / 256f);
        }
        if (p.Blend != 0) o.Blend = p.Blend;
    }

    private void RunActions(int frame, int depth)
    {
        if (!player.EnableActions || depth > 8 || frame < 0 || frame >= Def.FrameCount) return;
        foreach (var cmd in Def.Frames[frame].Commands)
        {
            if (cmd is not DoActionCmd a || a.ActionId < 0 || a.ActionId >= File.Actions.Count) continue;
            int before = CurrentFrame;
            Execute(File.Actions[a.ActionId]);
            if (CurrentFrame != before)
            {
                RunActions(CurrentFrame, depth + 1);
                return;
            }
        }
    }

    /// <summary>単純なタイムライン制御 (stop/play/gotoFrame/gotoLabel) のみ解釈する。</summary>
    private void Execute(byte[] code)
    {
        // 複雑なスクリプト (push 等を含む) は実行しない
        int i = 0;
        var ops = new List<(byte op, int arg)>();
        while (i < code.Length)
        {
            byte op = code[i];
            if (op == 0) break;
            if (op >= 0x80)
            {
                if (i + 3 > code.Length) return;
                int len = code[i + 1] | (code[i + 2] << 8);
                int arg = len >= 2 && i + 5 <= code.Length ? code[i + 3] | (code[i + 4] << 8) : 0;
                if (op != 0x81 && op != 0x8C) return;
                ops.Add((op, arg));
                i += 3 + len;
            }
            else
            {
                if (op != 0x06 && op != 0x07) return;
                ops.Add((op, 0));
                i++;
            }
        }
        foreach (var (op, arg) in ops)
        {
            switch (op)
            {
                case 0x06: Playing = true; break;
                case 0x07: Playing = false; break;
                case 0x81: GotoInternal(arg); break;
                case 0x8C:
                {
                    int f = Def.FindLabel(arg);
                    if (f < 0) f = Def.FindLabel(File.Sym(arg));
                    if (f >= 0) GotoInternal(f);
                    break;
                }
            }
        }
    }

    public IEnumerable<SpriteInstance> Descendants()
    {
        foreach (var o in List.Values)
        {
            if (o.Sprite == null) continue;
            yield return o.Sprite;
            foreach (var d in o.Sprite.Descendants()) yield return d;
        }
    }
}

/// <summary>LMB ファイル 1 つ分の再生状態。</summary>
public sealed class Player
{
    public LmbFile File { get; }
    public SpriteInstance? Root { get; private set; }
    public bool EnableActions = true;

    public Player(LmbFile file) { File = file; }

    public void Start(SpriteDef? def)
    {
        Root = null;
        if (def == null) return;
        Root = new SpriteInstance(this, def);
        Root.Init();
        Root.JustCreated = false;
    }

    public void Tick() => Root?.Tick();
}
