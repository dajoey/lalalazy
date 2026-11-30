using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using ECommons.DalamudServices;
using ECommons.Logging;
using LalaUiKit;
using RotationSolver.Basic.Configuration;
using RotationSolver.UI.Pvp;

namespace RotationSolver.UI;

// Fork: the tic-tac-toe easter egg draws the suite shell (68 px header band with the brand chip, the
// status pill and the drawn close box, the board on a card, a footer band with the primary Reset)
// instead of Dalamud's native title bar; the game logic below is unchanged. Upstream merges keep this
// shell (nightly runbook, PvPSolver preserve list).
internal class EasterEggWindow : Window
{
	// Fork: no native title bar (the drawn header band replaces it) and no window scrollbar: the fixed
	// first-use size fits the header band, the board card and the footer band.
	private const ImGuiWindowFlags BaseFlags = ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoResize
		| ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse;

	private enum Cell { Empty, X, O }
	private readonly Cell[] _board = new Cell[9];
	private bool _playerTurn = true; // Player is X
	private bool _gameOver = false;
	private string _status = "You are X. Click to play.";
	private const float CellSize = 64f; // px, times the global scale

	private static readonly Random _rng = new();
	private bool _aiBlunderThisGame = false; // 1/1000 chance per match to intentionally blunder once
	private bool _aiBlunderUsed = false;

	public EasterEggWindow() : base("PvP Solver Lab — Tic‑tac‑toe", BaseFlags)
	{
		Size = new Vector2(360, 456); // Fork: fits the header band, the board card and the footer band with no dead space.
		SizeCondition = ImGuiCond.FirstUseEver;
		RespectCloseHotkey = true;
	}

	public override bool DrawConditions()
	{
		return Svc.ClientState.IsLoggedIn;
	}

	public override void OnOpen()
	{
		Reset();
		base.OnOpen();
	}

	public override void Draw()
	{
		PvpApprovedChrome.BeginFrame();
		Theme.PushFrame();
		try
		{
			Vector2 winPos = ImGui.GetWindowPos();
			Vector2 winSize = ImGui.GetWindowSize();
			PvpApprovedChrome.WindowPos = winPos;
			PvpApprovedChrome.WindowSize = winSize;
			float gutter = PopupChrome.Gutter(winSize.X);
			ImDrawListPtr draw = ImGui.GetWindowDrawList();

			// Top bar: the 68 px band with the brand chip and the drawn close box; the status pill sits
			// between them, centred in the brand row.
			float y = PopupChrome.HeaderBand(draw, winPos, winSize.X, gutter, PvpApprovedChrome.BrandName, "##easterEggClose", out bool close);
			if (close)
			{
				IsOpen = false;
			}

			(string pillLabel, UiState pillState) = PillState();
			float pillWidth = PvpApprovedChrome.StatusPillWidth();
			Vector2 pillPos = winPos + new Vector2(winSize.X - gutter - PopupChrome.Control - PopupChrome.Gap - pillWidth, 16f);
			PvpApprovedChrome.StatusPill(draw, pillPos, new Vector2(pillWidth, PvpApprovedChrome.ControlHeight), pillLabel, pillState);

			DrawBody(winSize.X, gutter, y, MathF.Max(80f, winSize.Y - PopupChrome.FooterHeight - y));
			DrawFooter(draw, winPos, winSize, gutter);
		}
		finally
		{
			Theme.PopFrame();
		}
	}

	// The board card: the 3x3 grid centred, the status line under it, then the bored line.
	private void DrawBody(float width, float gutter, float top, float height)
	{
		ImGui.SetCursorPos(new Vector2(0, top));
		using var vars = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(gutter, 16f))
			.Push(ImGuiStyleVar.ChildBorderSize, 0f);
		// Fork: the board card never scrolls; a window size that does not fit it must show as clipped
		// content in the harness renders, not as a scrollbar.
		using var child = ImRaii.Child("##easterEggBody", new Vector2(width, height), false,
			ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
		if (!child)
		{
			return;
		}

		PvpApprovedChrome.Card("easter_egg_board", DrawBoardCard);
	}

	private void DrawBoardCard()
	{
		Vector2 contentOrigin = ImGui.GetCursorScreenPos();
		float cell = CellSize * ImGui.GetIO().FontGlobalScale;
		float gapX = Theme.ItemSpacing.X;
		float gapY = Theme.ItemSpacing.Y;
		float boardWidth = (3 * cell) + (2 * gapX);
		float boardHeight = (3 * cell) + (2 * gapY);
		float xOffset = MathF.Max(0f, (ImGui.GetContentRegionAvail().X - boardWidth) / 2f);

		for (int r = 0; r < 3; r++)
		{
			for (int c = 0; c < 3; c++)
			{
				int i = (r * 3) + c;
				ImGui.PushID(i);
				ImGui.SetCursorScreenPos(contentOrigin + new Vector2(xOffset + (c * (cell + gapX)), r * (cell + gapY)));
				bool clicked = ImGui.Button(RenderCell(_board[i]), new Vector2(cell, cell));
				if (ImGui.IsItemHovered())
				{
					ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
				}

				if (clicked && !_gameOver && _playerTurn && _board[i] == Cell.Empty)
				{
					_board[i] = Cell.X;
					if (CheckWin(_board, Cell.X))
					{
						_gameOver = true;
						_status = "You win!";
						try
						{
							OtherConfiguration.RotationSolverRecord.TicTacToeWinStar = true;
							OtherConfiguration.SaveRotationSolverRecord();
						}
						catch { /* non-fatal */ }
					}
					else if (IsDraw(_board))
					{
						_gameOver = true;
						_status = "Draw.";
					}
					else
					{
						_playerTurn = false;
						AIMove();
					}
				}

				ImGui.PopID();
			}
		}

		ImGui.SetCursorScreenPos(contentOrigin + new Vector2(0, boardHeight + gapY));
		PvpApprovedChrome.Para(_status, 1f, Theme.TextPrimary, 8);
		PvpApprovedChrome.Para("I made this because i was bored", Theme.SecondaryScale, Theme.TextSecondary, 0);
	}

	// The footer band: the state's "State · action" line on the left, the primary Reset on the right.
	private void DrawFooter(ImDrawListPtr draw, Vector2 winPos, Vector2 winSize, float gutter)
	{
		float top = winSize.Y - PopupChrome.FooterHeight;
		PopupChrome.FooterBand(draw, winPos, winSize, top);
		const float control = PopupChrome.Control;
		float buttonY = top + ((PopupChrome.FooterHeight - control) / 2f);

		(string pillLabel, UiState pillState) = PillState();
		string action = pillState == UiState.Running ? "click an empty square" : "Reset for a new game";
		float lh = PvpApprovedChrome.LineHeight();
		float textY = top + ((PopupChrome.FooterHeight - lh) / 2f);
		Vector2 dotCentre = winPos + new Vector2(gutter + 16f + Theme.DotRadius, textY + (lh / 2f));
		draw.AddCircleFilled(dotCentre, Theme.DotRadius, Theme.Pack(Copy.MarkColor(pillState)));
		PvpApprovedChrome.Text(draw, new Vector2(dotCentre.X + Theme.DotRadius + 8f, textY), $"{pillLabel} · {action}", Theme.TextSecondary);

		float resetWidth = PvpApprovedChrome.ButtonWidth("Reset", 96f);
		if (PvpApprovedChrome.Button("easter_egg_reset", "Reset", winPos + new Vector2(winSize.X - gutter - resetWidth, buttonY), new Vector2(resetWidth, control),
				PvpApprovedChrome.ButtonStyle.Accent))
		{
			Reset();
		}
	}

	// The pill follows the game state: a game in progress is the player's turn; a finished game is idle.
	private (string Label, UiState State) PillState()
	{
		if (!_gameOver)
		{
			return ("Your turn", UiState.Running);
		}

		if (CheckWin(_board, Cell.X))
		{
			return ("You win", UiState.Idle);
		}

		if (CheckWin(_board, Cell.O))
		{
			return ("RSR wins", UiState.Idle);
		}

		return ("Draw", UiState.Idle);
	}

	private static string RenderCell(Cell c)
	{
		return c switch
		{
			Cell.X => "X",
			Cell.O => "O",
			_ => " ",
		};
	}

	private void Reset()
	{
		Array.Fill(_board, Cell.Empty);
		_playerTurn = true;
		_gameOver = false;
		_status = "You are X. Click to play.";
		// 1/1000 chance at the start of each match for the AI to intentionally make one bad move
		_aiBlunderThisGame = _rng.Next(0, 1000) == 0;
		_aiBlunderUsed = false;
	}

	private void AIMove()
	{
		try
		{
			int move;
			if (_aiBlunderThisGame && !_aiBlunderUsed)
			{
				move = FindWorstMoveMinimax();
				if (move >= 0)
				{
					_aiBlunderUsed = true; // consume the one-time blunder
				}
				else
				{
					move = FindBestMoveMinimax();
				}
			}
			else
			{
				move = FindBestMoveMinimax();
			}
			if (move < 0)
			{
				// Fallback (should never happen): pick first empty
				move = Array.FindIndex(_board, c => c == Cell.Empty);
			}

			if (move >= 0)
			{
				_board[move] = Cell.O;
			}

			if (CheckWin(_board, Cell.O))
			{
				_gameOver = true;
				_status = "RSR wins!";
			}
			else if (IsDraw(_board))
			{
				_gameOver = true;
				_status = "Draw.";
			}
			else
			{
				_playerTurn = true;
				_status = "Your turn.";
			}
		}
		catch (Exception ex)
		{
			PluginLog.Warning($"TicTacToe AI error: {ex.Message}");
			_playerTurn = true;
		}
	}

	// Minimax with alpha-beta pruning (AI is O and maximizes)
	private int FindBestMoveMinimax()
	{
		int bestScore = int.MinValue;
		int bestMove = -1;
		for (int i = 0; i < 9; i++)
		{
			if (_board[i] != Cell.Empty) continue;
			_board[i] = Cell.O;
			int score = Minimax(_board, aiTurn: false, depth: 0, alpha: int.MinValue + 1, beta: int.MaxValue - 1);
			_board[i] = Cell.Empty;
			if (score > bestScore)
			{
				bestScore = score;
				bestMove = i;
			}
		}
		return bestMove;
	}

	private int FindWorstMoveMinimax()
	{
		int worstScore = int.MaxValue;
		int worstMove = -1;
		for (int i = 0; i < 9; i++)
		{
			if (_board[i] != Cell.Empty) continue;
			_board[i] = Cell.O;
			int score = Minimax(_board, aiTurn: false, depth: 0, alpha: int.MinValue + 1, beta: int.MaxValue - 1);
			_board[i] = Cell.Empty;
			if (score < worstScore)
			{
				worstScore = score;
				worstMove = i;
			}
		}
		return worstMove;
	}

	private static int Minimax(Cell[] board, bool aiTurn, int depth, int alpha, int beta)
	{
		var (terminal, score) = EvaluateTerminal(board, depth);
		if (terminal) return score;

		if (aiTurn)
		{
			int best = int.MinValue;
			for (int i = 0; i < 9; i++)
			{
				if (board[i] != Cell.Empty) continue;
				board[i] = Cell.O;
				best = Math.Max(best, Minimax(board, false, depth + 1, alpha, beta));
				board[i] = Cell.Empty;
				alpha = Math.Max(alpha, best);
				if (beta <= alpha) break;
			}
			return best;
		}
		else
		{
			int best = int.MaxValue;
			for (int i = 0; i < 9; i++)
			{
				if (board[i] != Cell.Empty) continue;
				board[i] = Cell.X;
				best = Math.Min(best, Minimax(board, true, depth + 1, alpha, beta));
				board[i] = Cell.Empty;
				beta = Math.Min(beta, best);
				if (beta <= alpha) break;
			}
			return best;
		}
	}

	private static (bool terminal, int score) EvaluateTerminal(Cell[] board, int depth)
	{
		if (CheckWin(board, Cell.O)) return (true, 10 - depth);
		if (CheckWin(board, Cell.X)) return (true, depth - 10);
		if (IsDraw(board)) return (true, 0);
		return (false, 0);
	}

	private static bool IsDraw(Cell[] board)
	{
		for (int i = 0; i < board.Length; i++)
		{
			if (board[i] == Cell.Empty) return false;
		}
		return true;
	}

	private static bool CheckWin(Cell[] board, Cell who)
	{
		foreach (var (a, b, c) in Lines())
		{
			if (board[a] == who && board[b] == who && board[c] == who) return true;
		}
		return false;
	}

	private static IEnumerable<(int a, int b, int c)> Lines()
	{
		yield return (0, 1, 2);
		yield return (3, 4, 5);
		yield return (6, 7, 8);
		yield return (0, 3, 6);
		yield return (1, 4, 7);
		yield return (2, 5, 8);
		yield return (0, 4, 8);
		yield return (2, 4, 6);
	}
}
