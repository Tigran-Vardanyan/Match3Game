using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Match3;

enum BonusType { None, Line, Bomb }
enum GameState { Menu, Playing, GameOver }

class Piece
{
    public int Kind;                 // 0..4 = colour/shape
    public BonusType Bonus;
    public bool Horizontal;          // Line direction
    public Vector2 Pos, Target;
    public float Speed = 400;
    public bool Dead;                // being destroyed (fading out)
    public float DeadT;              // 0..1 fade progress
    public float Pop;                // short "just created" animation
}

class Destroyer { public Vector2 Pos, Dir; public int Kind; public int LastR, LastC; }
class Fuse { public int R, C; public float T; }
class Flash { public Vector2 Pos; public float Age; }
class MatchGroup
{
    public HashSet<(int r, int c)> Cells = new();
    public BonusType Bonus;
    public bool Horizontal;
    public int SpotR, SpotC;
}
record struct Run(bool H, int R, int C, int Len, int Kind)
{
    public bool Contains(int r, int c) =>
        H ? r == R && c >= C && c < C + Len : c == C && r >= R && r < R + Len;
    public IEnumerable<(int r, int c)> Cells()
    {
        for (int k = 0; k < Len; k++) yield return H ? (R, C + k) : (R + k, C);
    }
}

public class Match3Game : Game
{
    // ---- layout / tuning ----
    const int N = 8, Cell = 64;
    const int BoardX = 44, BoardY = 150;
    const int ScreenW = 600, ScreenH = 720;
    const float GameSeconds = 60f;
    const float BombDelay = 0.25f;       // 250 ms
    const float DestroyerSpeed = 650f;
    const int PointsPerPiece = 10;

    static readonly Color[] Palette =
    {
        new(232, 64, 64), new(70, 200, 95), new(64, 134, 240), new(250, 212, 52), new(176, 96, 224),
    };

    readonly GraphicsDeviceManager graphics;
    SpriteBatch sb;
    Texture2D px, ring, triangle;
    Texture2D[] shapes = new Texture2D[5];
    readonly RasterizerState scissor = new() { ScissorTestEnable = true };

    readonly Random rng = new();
    Piece[,] grid = new Piece[N, N];
    readonly List<Destroyer> destroyers = new();
    readonly List<Fuse> fuses = new();
    readonly List<Flash> flashes = new();
    IEnumerator<object> routine;         // currently running animated sequence
    (int r, int c)? selected;

    GameState state = GameState.Menu;
    int score;
    float timeLeft;
    float clock;
    MouseState prevMouse;

    readonly Rectangle playBtn = new(200, 400, 200, 80);
    readonly Rectangle okBtn = new(225, 430, 150, 60);

    public Match3Game()
    {
        graphics = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth = ScreenW,
            PreferredBackBufferHeight = ScreenH,
        };
        IsMouseVisible = true;
        Window.Title = "Match-3";
    }

    // =====================================================================
    //  Content (all generated in code)
    // =====================================================================
    protected override void LoadContent()
    {
        sb = new SpriteBatch(GraphicsDevice);
        px = new Texture2D(GraphicsDevice, 1, 1);
        px.SetData(new[] { Color.White });

        const int S = 64;
        shapes[0] = MakeShape(S, (x, y) => x * x + y * y <= 0.9f);                       // circle
        shapes[1] = MakeShape(S, (x, y) =>                                                 // rounded square
        {
            float dx = MathF.Max(MathF.Abs(x) - 0.6f, 0), dy = MathF.Max(MathF.Abs(y) - 0.6f, 0);
            return MathF.Abs(x) <= 0.85f && MathF.Abs(y) <= 0.85f && dx * dx + dy * dy <= 0.0625f;
        });
        triangle = MakeShape(S, (x, y) => y >= -0.9f && y <= 0.8f && MathF.Abs(x) <= (y + 0.9f) / 1.7f * 0.98f);
        shapes[2] = triangle;                                                              // triangle
        shapes[3] = MakeShape(S, (x, y) => MathF.Abs(x) + MathF.Abs(y) <= 0.95f);        // diamond
        shapes[4] = MakeShape(S, (x, y) =>                                                 // hexagon
            MathF.Abs(y) <= 0.84f && 0.866f * MathF.Abs(x) + 0.5f * MathF.Abs(y) <= 0.84f);
        ring = MakeShape(S, (x, y) => { float d = MathF.Sqrt(x * x + y * y); return d <= 1f && d >= 0.84f; });
    }

    Texture2D MakeShape(int size, Func<float, float, bool> inside)
    {
        var data = new Color[size * size];
        const int ss = 4;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int hit = 0;
                for (int sy = 0; sy < ss; sy++)
                    for (int sx = 0; sx < ss; sx++)
                    {
                        float nx = (x + (sx + 0.5f) / ss) / size * 2 - 1;
                        float ny = (y + (sy + 0.5f) / ss) / size * 2 - 1;
                        if (inside(nx, ny)) hit++;
                    }
                data[y * size + x] = Color.White * (hit / (float)(ss * ss));   // premultiplied
            }
        var tex = new Texture2D(GraphicsDevice, size, size);
        tex.SetData(data);
        return tex;
    }

    // =====================================================================
    //  Update
    // =====================================================================
    protected override void Update(GameTime gameTime)
    {
        float dt = MathF.Min((float)gameTime.ElapsedGameTime.TotalSeconds, 0.05f);
        clock += dt;
        var ms = Mouse.GetState();
        bool click = ms.LeftButton == ButtonState.Pressed && prevMouse.LeftButton == ButtonState.Released;
        prevMouse = ms;

        switch (state)
        {
            case GameState.Menu:
                if (click && playBtn.Contains(ms.Position)) StartGame();
                break;
            case GameState.Playing:
                UpdatePlaying(dt, ms, click);
                break;
            case GameState.GameOver:
                if (click && okBtn.Contains(ms.Position)) state = GameState.Menu;
                break;
        }
        base.Update(gameTime);
    }

    void UpdatePlaying(float dt, MouseState ms, bool click)
    {
        timeLeft = MathF.Max(0, timeLeft - dt);
        MovePieces(dt);
        UpdateEffects(dt);

        if (routine != null && !routine.MoveNext()) routine = null;
        if (routine != null) return;               // animations running: input blocked

        if (timeLeft <= 0) { state = GameState.GameOver; selected = null; return; }
        if (click) HandleClick(ms.Position);
    }

    void StartGame()
    {
        score = 0;
        timeLeft = GameSeconds;
        selected = null;
        routine = null;
        destroyers.Clear(); fuses.Clear(); flashes.Clear();
        grid = new Piece[N, N];
        var kinds = GenerateBoardKinds();
        for (int r = 0; r < N; r++)
            for (int c = 0; c < N; c++)
            {
                var p = new Piece { Kind = kinds[r, c] };
                Place(p, r, c);
                p.Pos = p.Target;
            }
        state = GameState.Playing;
    }

    void HandleClick(Point m)
    {
        int c = (m.X - BoardX) >= 0 ? (m.X - BoardX) / Cell : -1;
        int r = (m.Y - BoardY) >= 0 ? (m.Y - BoardY) / Cell : -1;
        if (r < 0 || r >= N || c < 0 || c >= N) { selected = null; return; }

        if (selected == null) { selected = (r, c); return; }
        var s = selected.Value;
        if (s == (r, c)) { selected = null; return; }
        if (Math.Abs(s.r - r) + Math.Abs(s.c - c) == 1)
        {
            selected = null;
            routine = DoSwap(s, (r, c)).GetEnumerator();
        }
        else selected = null;                      // not adjacent: reset selection
    }

    // ---- movement of pieces toward their cells ----
    void MovePieces(float dt)
    {
        foreach (var p in grid)
        {
            if (p == null) continue;
            if (p.Dead) p.DeadT = MathF.Min(1, p.DeadT + dt / 0.25f);
            if (p.Pop > 0) p.Pop -= dt;
            var d = p.Target - p.Pos;
            float dist = d.Length();
            if (dist < 0.01f) { p.Pos = p.Target; p.Speed = 400; continue; }
            p.Speed = MathF.Min(p.Speed + 5000 * dt, 1600);
            float step = p.Speed * dt;
            if (step >= dist) { p.Pos = p.Target; p.Speed = 400; }
            else p.Pos += d / dist * step;
        }
    }

    // ---- destroyers, bomb fuses, flashes ----
    void UpdateEffects(float dt)
    {
        for (int i = destroyers.Count - 1; i >= 0; i--)
        {
            if (i >= destroyers.Count) continue;
            var d = destroyers[i];
            d.Pos += d.Dir * DestroyerSpeed * dt;
            int c = (int)MathF.Floor((d.Pos.X - BoardX) / Cell);
            int r = (int)MathF.Floor((d.Pos.Y - BoardY) / Cell);
            if (r < 0 || r >= N || c < 0 || c >= N) { destroyers.RemoveAt(i); continue; }
            if (r != d.LastR || c != d.LastC) { d.LastR = r; d.LastC = c; Kill(r, c); }
        }
        for (int i = fuses.Count - 1; i >= 0; i--)
        {
            if (i >= fuses.Count) continue;
            var f = fuses[i];
            f.T -= dt;
            if (f.T > 0) continue;
            fuses.RemoveAt(i);
            flashes.Add(new Flash { Pos = CellCenter(f.R, f.C) });
            for (int r = f.R - 1; r <= f.R + 1; r++)
                for (int c = f.C - 1; c <= f.C + 1; c++)
                    if (r >= 0 && r < N && c >= 0 && c < N) Kill(r, c);
        }
        for (int i = flashes.Count - 1; i >= 0; i--)
        {
            flashes[i].Age += dt;
            if (flashes[i].Age > 0.35f) flashes.RemoveAt(i);
        }
    }

    /// <summary>Destroy one element; if it is a bonus, trigger it.</summary>
    void Kill(int r, int c)
    {
        var p = grid[r, c];
        if (p == null || p.Dead) return;
        p.Dead = true; p.DeadT = 0;
        score += PointsPerPiece;
        if (p.Bonus == BonusType.Line)
        {
            var dir = p.Horizontal ? new Vector2(1, 0) : new Vector2(0, 1);
            foreach (var d in new[] { dir, -dir })
                destroyers.Add(new Destroyer { Pos = CellCenter(r, c), Dir = d, Kind = p.Kind, LastR = r, LastC = c });
        }
        else if (p.Bonus == BonusType.Bomb)
            fuses.Add(new Fuse { R = r, C = c, T = BombDelay });
    }

    bool EffectsActive()
    {
        if (destroyers.Count > 0 || fuses.Count > 0) return true;
        foreach (var p in grid) if (p != null && p.Dead && p.DeadT < 1) return true;
        return false;
    }

    // =====================================================================
    //  Animated sequences (run as coroutines, one step per frame)
    // =====================================================================
    IEnumerable<object> WaitSettled()
    {
        while (true)
        {
            bool all = true;
            foreach (var p in grid) if (p != null && p.Pos != p.Target) { all = false; break; }
            if (all) yield break;
            yield return null;
        }
    }

    IEnumerable<object> DoSwap((int r, int c) a, (int r, int c) b)
    {
        Swap(a, b);
        foreach (var _ in WaitSettled()) yield return null;

        // the element the player moved (first click) now sits in cell b
        var groups = FindMatches(b, a);
        if (groups.Count == 0)
        {
            Swap(a, b);                            // no match: swap back
            foreach (var _ in WaitSettled()) yield return null;
            yield break;
        }
        foreach (var _ in Resolve(groups)) yield return null;
    }

    IEnumerable<object> Resolve(List<MatchGroup> groups)
    {
        while (groups.Count > 0)
        {
            ApplyGroups(groups);
            while (EffectsActive()) yield return null;
            ClearDead();
            Gravity();
            foreach (var _ in WaitSettled()) yield return null;
            groups = FindMatches(null, null);      // cascades
        }
        if (!HasMoves(KindGrid()))
        {
            Reshuffle();
            foreach (var _ in WaitSettled()) yield return null;
        }
    }

    // =====================================================================
    //  Board logic
    // =====================================================================
    static Vector2 CellCenter(int r, int c) => new(BoardX + c * Cell + Cell / 2f, BoardY + r * Cell + Cell / 2f);

    void Place(Piece p, int r, int c) { grid[r, c] = p; p.Target = CellCenter(r, c); }

    void Swap((int r, int c) a, (int r, int c) b)
    {
        var pa = grid[a.r, a.c]; var pb = grid[b.r, b.c];
        Place(pb, a.r, a.c); Place(pa, b.r, b.c);
    }

    void ClearDead()
    {
        for (int r = 0; r < N; r++)
            for (int c = 0; c < N; c++)
                if (grid[r, c] != null && grid[r, c].Dead) grid[r, c] = null;
    }

    /// <summary>Pieces fall down into gaps; new ones drop in from above the board.</summary>
    void Gravity()
    {
        for (int c = 0; c < N; c++)
        {
            int w = N - 1;
            for (int r = N - 1; r >= 0; r--)
            {
                var p = grid[r, c];
                if (p == null) continue;
                grid[r, c] = null;
                Place(p, w, c);
                w--;
            }
            int missing = w + 1;
            for (int r = w; r >= 0; r--)
            {
                var p = new Piece { Kind = rng.Next(5) };
                p.Pos = new Vector2(CellCenter(0, c).X, BoardY + (r - missing) * Cell + Cell / 2f);
                Place(p, r, c);
            }
        }
    }

    void Reshuffle()
    {
        var kinds = GenerateBoardKinds();
        for (int c = 0; c < N; c++)
            for (int r = 0; r < N; r++)
            {
                var p = new Piece { Kind = kinds[r, c] };
                p.Pos = new Vector2(CellCenter(0, c).X, BoardY + (r - N) * Cell + Cell / 2f);
                Place(p, r, c);
            }
    }

    int[,] GenerateBoardKinds()
    {
        var k = new int[N, N];
        do
        {
            for (int r = 0; r < N; r++)
                for (int c = 0; c < N; c++)
                {
                    var options = new List<int>();
                    for (int v = 0; v < 5; v++)
                    {
                        if (c >= 2 && k[r, c - 1] == v && k[r, c - 2] == v) continue;
                        if (r >= 2 && k[r - 1, c] == v && k[r - 2, c] == v) continue;
                        options.Add(v);
                    }
                    k[r, c] = options[rng.Next(options.Count)];
                }
        } while (!HasMoves(k));
        return k;
    }

    int[,] KindGrid()
    {
        var k = new int[N, N];
        for (int r = 0; r < N; r++)
            for (int c = 0; c < N; c++) k[r, c] = grid[r, c]?.Kind ?? -1;
        return k;
    }

    static bool HasMoves(int[,] k)
    {
        for (int r = 0; r < N; r++)
            for (int c = 0; c < N; c++)
            {
                if (c + 1 < N && TrySwap(k, r, c, r, c + 1)) return true;
                if (r + 1 < N && TrySwap(k, r, c, r + 1, c)) return true;
            }
        return false;
    }

    static bool TrySwap(int[,] k, int r1, int c1, int r2, int c2)
    {
        (k[r1, c1], k[r2, c2]) = (k[r2, c2], k[r1, c1]);
        bool ok = LineAt(k, r1, c1) || LineAt(k, r2, c2);
        (k[r1, c1], k[r2, c2]) = (k[r2, c2], k[r1, c1]);
        return ok;
    }

    static bool LineAt(int[,] k, int r, int c)
    {
        int v = k[r, c];
        if (v < 0) return false;
        int h = 1, w = 1;
        for (int i = c - 1; i >= 0 && k[r, i] == v; i--) h++;
        for (int i = c + 1; i < N && k[r, i] == v; i++) h++;
        for (int i = r - 1; i >= 0 && k[i, c] == v; i--) w++;
        for (int i = r + 1; i < N && k[i, c] == v; i++) w++;
        return h >= 3 || w >= 3;
    }

    /// <summary>
    /// Finds all matches. Overlapping/crossing runs of one colour are merged into one group,
    /// and each group decides which bonus (if any) it creates and where.
    /// pref1/pref2 = cells the player moved (bonus appears there if they are part of the match).
    /// </summary>
    List<MatchGroup> FindMatches((int r, int c)? pref1, (int r, int c)? pref2)
    {
        var runs = new List<Run>();
        for (int r = 0; r < N; r++)
        {
            int c = 0;
            while (c < N)
            {
                var p = grid[r, c];
                if (p == null || p.Dead) { c++; continue; }
                int e = c + 1;
                while (e < N && grid[r, e] != null && !grid[r, e].Dead && grid[r, e].Kind == p.Kind) e++;
                if (e - c >= 3) runs.Add(new Run(true, r, c, e - c, p.Kind));
                c = e;
            }
        }
        for (int c = 0; c < N; c++)
        {
            int r = 0;
            while (r < N)
            {
                var p = grid[r, c];
                if (p == null || p.Dead) { r++; continue; }
                int e = r + 1;
                while (e < N && grid[e, c] != null && !grid[e, c].Dead && grid[e, c].Kind == p.Kind) e++;
                if (e - r >= 3) runs.Add(new Run(false, r, c, e - r, p.Kind));
                r = e;
            }
        }

        var parent = Enumerable.Range(0, runs.Count).ToArray();
        int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
        for (int i = 0; i < runs.Count; i++)
            for (int j = i + 1; j < runs.Count; j++)
                if (runs[i].H != runs[j].H && (runs[i].H ? Cross(runs[i], runs[j]) : Cross(runs[j], runs[i])))
                    parent[Find(i)] = Find(j);

        var byRoot = new Dictionary<int, List<Run>>();
        for (int i = 0; i < runs.Count; i++)
        {
            int root = Find(i);
            if (!byRoot.TryGetValue(root, out var list)) byRoot[root] = list = new List<Run>();
            list.Add(runs[i]);
        }

        var result = new List<MatchGroup>();
        foreach (var list in byRoot.Values)
        {
            var g = new MatchGroup();
            foreach (var run in list) foreach (var cell in run.Cells()) g.Cells.Add(cell);

            (int r, int c)? cross = null;
            foreach (var h in list.Where(x => x.H))
                foreach (var v in list.Where(x => !x.H))
                    if (cross == null && Cross(h, v)) cross = (h.R, v.C);

            var best = list.OrderByDescending(x => x.Len).First();
            if (cross != null)
            {
                g.Bonus = BonusType.Bomb;               // crossing combination
                (g.SpotR, g.SpotC) = cross.Value;
            }
            else if (best.Len >= 4)
            {
                g.Bonus = best.Len >= 5 ? BonusType.Bomb : BonusType.Line;
                g.Horizontal = best.H;
                (int r, int c) spot = (best.H ? best.R : best.R + best.Len / 2, best.H ? best.C + best.Len / 2 : best.C);
                if (pref1 is { } p1 && best.Contains(p1.r, p1.c)) spot = p1;
                else if (pref2 is { } p2 && best.Contains(p2.r, p2.c)) spot = p2;
                (g.SpotR, g.SpotC) = spot;
            }
            result.Add(g);
        }
        return result;
    }

    static bool Cross(Run h, Run v) => v.C >= h.C && v.C < h.C + h.Len && h.R >= v.R && h.R < v.R + v.Len;

    void ApplyGroups(List<MatchGroup> groups)
    {
        foreach (var g in groups)
        {
            Piece spotPiece = null;
            if (g.Bonus != BonusType.None)
            {
                spotPiece = grid[g.SpotR, g.SpotC];
                if (spotPiece.Bonus != BonusType.None) spotPiece = null;   // existing bonus just triggers
            }
            foreach (var (r, c) in g.Cells)
            {
                if (spotPiece != null && r == g.SpotR && c == g.SpotC) continue;
                Kill(r, c);
            }
            if (spotPiece != null)
            {
                spotPiece.Bonus = g.Bonus;
                spotPiece.Horizontal = g.Horizontal;
                spotPiece.Pop = 0.3f;
            }
        }
    }

    // =====================================================================
    //  Drawing
    // =====================================================================
    protected override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(new Color(24, 26, 48));
        var mouse = Mouse.GetState().Position;

        sb.Begin();
        if (state == GameState.Menu) DrawMenu(mouse);
        else DrawHud();
        sb.End();

        if (state != GameState.Menu)
        {
            sb.Begin();
            DrawBoardBackground();
            sb.End();

            GraphicsDevice.ScissorRectangle = new Rectangle(BoardX, BoardY, N * Cell, N * Cell);
            sb.Begin(rasterizerState: scissor);
            DrawPieces();
            DrawEffects();
            sb.End();

            if (state == GameState.GameOver)
            {
                sb.Begin();
                DrawGameOver(mouse);
                sb.End();
            }
        }
        base.Draw(gameTime);
    }

    void DrawButton(Rectangle rect, string text, Point mouse, int scale)
    {
        bool hover = rect.Contains(mouse);
        sb.Draw(px, new Rectangle(rect.X, rect.Y + 5, rect.Width, rect.Height), new Color(0, 0, 0, 120));
        sb.Draw(px, rect, hover ? new Color(90, 200, 120) : new Color(60, 160, 90));
        PixelFont.DrawCentered(sb, px, text, new Vector2(rect.Center.X, rect.Center.Y), scale, Color.White);
    }

    void DrawMenu(Point mouse)
    {
        PixelFont.DrawCentered(sb, px, "MATCH-3", new Vector2(ScreenW / 2f, 190), 10, Color.White);
        for (int i = 0; i < 5; i++)
        {
            float y = 300 + MathF.Sin(clock * 3 + i) * 10;
            sb.Draw(shapes[i], new Vector2(110 + i * 95, y), null, Palette[i], 0, new Vector2(32, 32), 1f, SpriteEffects.None, 0);
        }
        DrawButton(playBtn, "PLAY", mouse, 6);
    }

    void DrawHud()
    {
        PixelFont.Draw(sb, px, "SCORE: " + score, new Vector2(BoardX, 50), 4, Color.White);
        string t = "TIME: " + (int)MathF.Ceiling(timeLeft);
        var col = timeLeft <= 10 ? new Color(255, 90, 90) : Color.White;
        PixelFont.Draw(sb, px, t, new Vector2(BoardX + N * Cell - PixelFont.Width(t, 4), 50), 4, col);
    }

    void DrawBoardBackground()
    {
        sb.Draw(px, new Rectangle(BoardX - 8, BoardY - 8, N * Cell + 16, N * Cell + 16), new Color(12, 13, 28));
        for (int r = 0; r < N; r++)
            for (int c = 0; c < N; c++)
                sb.Draw(px, new Rectangle(BoardX + c * Cell, BoardY + r * Cell, Cell, Cell),
                    (r + c) % 2 == 0 ? new Color(44, 48, 84) : new Color(36, 39, 72));
    }

    void DrawPieces()
    {
        for (int r = 0; r < N; r++)
            for (int c = 0; c < N; c++)
            {
                var p = grid[r, c];
                if (p != null) DrawPiece(p, selected == (r, c));
            }
    }

    void DrawPiece(Piece p, bool isSelected)
    {
        float alpha = 1, scale = 56f / 64f, rot = 0;
        var tint = Palette[p.Kind];
        if (p.Dead) { alpha = 1 - p.DeadT; scale *= 1 + 0.4f * p.DeadT; }
        if (p.Pop > 0) scale *= 1 + 0.4f * MathF.Sin(p.Pop / 0.3f * MathF.PI);
        if (isSelected)
        {
            scale *= 1.12f + 0.08f * MathF.Sin(clock * 10);
            rot = 0.25f * MathF.Sin(clock * 8);
            tint = Color.Lerp(tint, Color.White, 0.35f);
            sb.Draw(ring, p.Pos, null, Color.White, 0, new Vector2(32, 32), 1.0f, SpriteEffects.None, 0);
        }
        var o = new Vector2(32, 32);
        sb.Draw(shapes[p.Kind], p.Pos, null, tint * alpha, rot, o, scale, SpriteEffects.None, 0);

        if (p.Bonus == BonusType.Line)
        {
            float a = alpha;
            if (p.Horizontal)
            {
                sb.Draw(px, p.Pos, null, Color.White * a, 0, new Vector2(.5f, .5f), new Vector2(30, 7), SpriteEffects.None, 0);
                sb.Draw(triangle, p.Pos + new Vector2(-21, 0), null, Color.White * a, -MathF.PI / 2, o, 0.28f, SpriteEffects.None, 0);
                sb.Draw(triangle, p.Pos + new Vector2(21, 0), null, Color.White * a, MathF.PI / 2, o, 0.28f, SpriteEffects.None, 0);
            }
            else
            {
                sb.Draw(px, p.Pos, null, Color.White * a, 0, new Vector2(.5f, .5f), new Vector2(7, 30), SpriteEffects.None, 0);
                sb.Draw(triangle, p.Pos + new Vector2(0, -21), null, Color.White * a, 0, o, 0.28f, SpriteEffects.None, 0);
                sb.Draw(triangle, p.Pos + new Vector2(0, 21), null, Color.White * a, MathF.PI, o, 0.28f, SpriteEffects.None, 0);
            }
            sb.Draw(ring, p.Pos, null, Color.White * (a * (0.5f + 0.4f * MathF.Sin(clock * 6))), 0, o, 0.95f, SpriteEffects.None, 0);
        }
        else if (p.Bonus == BonusType.Bomb)
        {
            sb.Draw(shapes[0], p.Pos, null, new Color(20, 20, 30) * alpha, 0, o, 0.45f, SpriteEffects.None, 0);
            sb.Draw(shapes[0], p.Pos + new Vector2(-5, -5), null, Color.White * alpha, 0, o, 0.12f, SpriteEffects.None, 0);
            sb.Draw(ring, p.Pos, null, Color.White * (alpha * (0.5f + 0.4f * MathF.Sin(clock * 6))), 0, o, 0.95f, SpriteEffects.None, 0);
        }
    }

    void DrawEffects()
    {
        var o = new Vector2(32, 32);
        foreach (var d in destroyers)
        {
            float rot = MathF.Atan2(d.Dir.Y, d.Dir.X) + MathF.PI / 2;
            for (int k = 4; k >= 1; k--)
                sb.Draw(triangle, d.Pos - d.Dir * (k * 14), null, Palette[d.Kind] * (0.5f - k * 0.1f), rot, o, 0.5f - k * 0.06f, SpriteEffects.None, 0);
            sb.Draw(triangle, d.Pos, null, Color.White, rot, o, 0.66f, SpriteEffects.None, 0);
            sb.Draw(triangle, d.Pos, null, Palette[d.Kind], rot, o, 0.5f, SpriteEffects.None, 0);
        }
        foreach (var f in fuses)
        {
            float t = 1 - f.T / BombDelay;
            sb.Draw(ring, CellCenter(f.R, f.C), null, Color.White * (0.3f + 0.5f * t), 0, o, 1.0f + t * 0.6f, SpriteEffects.None, 0);
        }
        foreach (var fl in flashes)
        {
            float t = fl.Age / 0.35f;
            sb.Draw(ring, fl.Pos, null, new Color(255, 230, 150) * (1 - t), 0, o, 1.2f + t * 1.6f, SpriteEffects.None, 0);
        }
    }

    void DrawGameOver(Point mouse)
    {
        sb.Draw(px, new Rectangle(0, 0, ScreenW, ScreenH), new Color(0, 0, 0, 170));
        sb.Draw(px, new Rectangle(90, 230, 420, 290), new Color(40, 44, 84));
        sb.Draw(px, new Rectangle(90, 230, 420, 6), Palette[3]);
        PixelFont.DrawCentered(sb, px, "GAME OVER", new Vector2(ScreenW / 2f, 295), 7, Color.White);
        PixelFont.DrawCentered(sb, px, "SCORE: " + score, new Vector2(ScreenW / 2f, 375), 5, Palette[3]);
        DrawButton(okBtn, "OK", mouse, 5);
    }
}
