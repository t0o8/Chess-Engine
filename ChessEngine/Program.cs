// See https://aka.ms/new-console-template for more information


using System.Diagnostics;
using System.Numerics;
using TOML;
using System.Collections.Generic;
Main.Start();

Task? searchTask = null;
while (true)
{
    string Msg = Console.ReadLine();
    
    if (string.IsNullOrEmpty(Msg)) continue;

    string[] SplitString = Msg.Split(" ");
    

    string Cmd = SplitString[0];

    switch (Cmd)
    {
        case "quit":
            Search.CancelSearch();
            return;
            break;
        case "uci":
            Console.WriteLine("id name SkibEngine V3.0");
            Console.WriteLine("id author Jason Jiang");
            Console.WriteLine("uciok");
            break;
        case "ucinewgame":
            TranspositionTable.Clear();
            break;
        case "position":

            int movesIndex = Array.IndexOf(SplitString, "moves");

            if (SplitString.Length > 1 && SplitString[1] == "startpos")
            {
                Main.SetupPosition("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1");
            } else if (SplitString.Contains("fen"))
            {
                int fenStartIndex = Array.IndexOf(SplitString, "fen") + 1;
                int fenEndIndex = movesIndex != -1 ? movesIndex : SplitString.Length;
                string fen = string.Join(" ", SplitString[fenStartIndex..fenEndIndex]);
                Main.SetupPosition(fen);
            }
            if (movesIndex != -1)
            {
                for (int i = movesIndex + 1; i < SplitString.Length; i++)
                {
                    int StartPos = BoardHelper.NumLetterToBoardPos(SplitString[i][0].ToString() + SplitString[i][1].ToString());
                    int EndPos = BoardHelper.NumLetterToBoardPos(SplitString[i][2].ToString() + SplitString[i][3].ToString());

                    Move move;

                    if (SplitString[i].Length > 4)
                    {
                        //promotion
                        move = new Move((ushort)StartPos, (ushort)EndPos).GetMoveWithMoveInfoPromotion(Main.position, SplitString[i][4]);
                    } else
                    {
                        move = new Move((ushort)StartPos, (ushort)EndPos).GetMoveWithMoveInfo(Main.position);
                    }

                    Main.position.MakeMove(move);
                }
            }
            break;
        case "isready":
            Console.WriteLine("readyok");
            break;
        case "go":
            //no ponder support yet
            if (SplitString.Contains("ponder"))
            {
                break;
            }
            bool IsPerft = false;
            TimeManager.ResetTimes();
            TimeManager.Nodes = 0;
            for (int i = 1; i < SplitString.Length; i++)
            {
                if (SplitString[i] == "wtime")
                {
                    TimeManager.WhiteTime = int.Parse(SplitString[i + 1]);
                    i++;
                } else if (SplitString[i] == "btime")
                {
                    TimeManager.BlackTime = int.Parse(SplitString[i + 1]);
                    i++;
                } else if (SplitString[i] == "movetime")
                {
                    TimeManager.SearchTime = int.Parse(SplitString[i + 1]);
                    i++;
                } else if (SplitString[i] == "winc")
                {
                    TimeManager.WhiteInc = int.Parse(SplitString[i + 1]);
                    i++;
                } else if (SplitString[i] == "binc")
                {
                    TimeManager.BlackInc = int.Parse(SplitString[i + 1]);
                    i++;
                } else if (SplitString[i] == "nodes") {
                    TimeManager.Nodes = int.Parse(SplitString[i + 1]);
                    i++;
                } else if (SplitString[i] == "perft")
                {
                    IsPerft = true;
                    await Task.Run(() =>
                    {
                        Benchmark.RunPositionPerftTest(Main.position, int.Parse(SplitString[i + 1]));
                    });
                }
            }
            if (IsPerft == true)
            {
                break;
            }
            searchTask = Task.Run(() =>
            {
                try
                {
                    Move FoundMove = Main.BeginSearch();
                    if (FoundMove.MoveInfo > 7)
                    {
                        char PromotionAddOn;

                        if ((FoundMove.MoveInfo & 3) == 0)
                        {
                            PromotionAddOn = 'n';
                        } else if ((FoundMove.MoveInfo & 3) == 1)
                        {
                            PromotionAddOn = 'b';
                        } else if ((FoundMove.MoveInfo & 3) == 2)
                        {
                            PromotionAddOn = 'r';
                        } else
                        {
                            PromotionAddOn = 'q';
                        }
                        Console.WriteLine("bestmove " + BoardHelper.NumberToBoardLetter(FoundMove.StartPos) + BoardHelper.NumberToBoardLetter(FoundMove.EndPos) + PromotionAddOn);
                    } else
                    {
                        if (FoundMove.IsNull == true)
                        {
                            Console.WriteLine("bestmove " + BoardHelper.NumberToBoardLetter(FoundMove.StartPos) + BoardHelper.NumberToBoardLetter(FoundMove.EndPos));
                        } else
                        {
                            Console.WriteLine("bestmove " + BoardHelper.NumberToBoardLetter(FoundMove.StartPos) + BoardHelper.NumberToBoardLetter(FoundMove.EndPos));
                        }
                    }
                } catch (Exception ex)
                {
                    Console.WriteLine("Search error occured: " + ex.ToString());
                }
            });
            break;
        case "perfttest":
            Benchmark.PerftTest();
            break;
        case "stop":
            if (searchTask != null)
            {
                Search.CancelSearch();
            }
            break;
        case "zobrist":
            Console.WriteLine(Main.position.ZobristHash);
            break;
        case "test":
            Console.WriteLine(MoveGeneration.GenerateAllPseudoLegalMoves(new Position("rnbqkbnr/1ppppppp/p7/8/8/3P4/PPP1PPPP/RNBQKBNR w KQkq - 0 2"), stackalloc Move[218], true));
            break;
        case "generatemagic":
            Task.Run(() =>
            {
                MagicNumberGenerator.StartMagicNumberGeneration();
            });
            break;
        case "printmagic":
            MagicNumberGenerator.StopGeneration();

            Console.WriteLine("Bishop Magics");
            for (int i = 0; i < 64; i++)
            {
                Console.Write(MagicNumberGenerator.BishopMagicNumbers[i] + ", ");
            }
            Console.WriteLine("");
            Console.WriteLine("Rook Magics");
            for (int i = 0; i < 64; i++)
            {
                Console.Write(MagicNumberGenerator.RookMagicNumbers[i] + ", ");
            }
            break;
    }
}

