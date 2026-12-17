# Match-3

A Match-3 game written in C# with [MonoGame](https://monogame.net/) (DesktopGL). All graphics and the font are generated in code, so no external assets are needed.

## Download and play (Windows)

No .NET installation is needed.

A ready-to-run build is included in the root of this repository.

1. Download the repository (**Code → Download ZIP**) and extract it, or clone it with `git clone`.
2. Open the extracted folder and run `Match3.exe`. It must stay in the same folder as `SDL2.dll` and `openal.dll`, so do not move it on its own.

## Running from source

Requires [.NET SDK 8.0](https://dotnet.microsoft.com/download) or newer.

```powershell
dotnet run -c Release
```

## How to play

- Press **Play** in the main menu.
- The board is 8×8 with five kinds of pieces. Click a piece, then click an adjacent one (horizontally or vertically) to swap them.
- Three or more identical pieces in a row disappear, and the pieces above fall down; new ones drop in from the top. If a swap does not create a match, the pieces swap back. Clicking a non-adjacent cell clears the selection.
- Every destroyed piece is worth 10 points.
- You have 60 seconds. When time runs out, a **Game Over** message appears, and the **Ok** button returns you to the main menu.

## Bonuses

| Combination | Bonus | Effect |
|---|---|---|
| 4 in a row | **Line** | Two Destroyers fly out in opposite directions (along the match direction) and destroy everything on their way to the edge of the board. |
| 5 or more in a row | **Bomb** | After 250 ms, destroys the 3×3 area around itself. |
| A horizontal and a vertical match (3+ each) crossing | **Bomb** | Created at the intersection. |

- A bonus appears in place of the piece the player moved; in cascades, it appears in the middle of the match. Its colour matches the pieces that formed it.
- A bonus triggers when it takes part in a match, is hit by a Destroyer, or is caught in an explosion. Bonuses can chain into each other.
- If no moves are left on the board, it is reshuffled.

## Project structure

| File | Purpose |
|---|---|
| `Program.cs` | Entry point |
| `Match3Game.cs` | Game logic, animation, rendering |
| `PixelFont.cs` | Built-in pixel font |
| `Match3.csproj` | Project file (.NET 8, MonoGame.Framework.DesktopGL) |

## How animation works

The turn logic (swap, removal, falling, cascades) is written as step-by-step iterators that advance one frame at a time. Pieces glide smoothly to their target cells, and player input is blocked while animations are running.
