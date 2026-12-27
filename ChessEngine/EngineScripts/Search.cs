using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Runtime.CompilerServices;
using System.Reflection.Metadata.Ecma335;



namespace TOML
{
    [SkipLocalsInit]
    public class Search
    {
        public static int branches = 0;
        public static int perftcount = 0;
        public static int EvaluatedPositions = 0;
        public static int TranspositionsUsed = 0;
        public static bool SearchCancelled = false;

        public static Stopwatch NPSStopWatch = new Stopwatch();

        static byte CurrentSearchDepth = 1;
        


        //time limit is in miliseconds
        public static Move BeginSearch(Position boardPosition, int timeLimit)
        {
            TimeManager.StartStopWatch();
            TimeManager.SetTimeLimit(timeLimit);

            NPSStopWatch.Restart();
            EvaluatedPositions = 0;

            CurrentSearchDepth = 1;
            SearchCancelled = false;

            KillerMoves.ResetTable();

            Span<Move> moveList = stackalloc Move[MoveGenConstants.MAX_POSSIBLE_LEGAL_MOVES];
            byte moveCount = MoveGeneration.GenerateAllPseudoLegalMoves(boardPosition, moveList);

            Span<int> moveValueList = stackalloc int[moveCount];

            Move bestMove = new Move();
            bool hasLegalMove = false;

            for (int i = 0; i < moveCount; i++)
            {
                if (boardPosition.IsLegal(moveList[i]) == true)
                {
                    hasLegalMove = true;
                    //set bestmove to the legal move incase search is cancelled immediately
                    bestMove = moveList[i];
                    break;
                } 
            }
            if (hasLegalMove == false)
            {
                //position is checkmate or stalemate
                if (boardPosition.CheckCount == 0)
                {
                    //stalemate
                    Console.WriteLine("info depth " + CurrentSearchDepth + " score cp 0");
                    return new Move();
                } else
                {
                    //checkmate

                    Console.WriteLine("info depth " + CurrentSearchDepth + " score mate 0");
                    return new Move();
                }
            }

            //iterative deepening
            while (SearchCancelled == false)
            {

                int lowerBound = EvaluationConstants.ABSOLUTE_LOWER_BOUND;
                int upperBound = EvaluationConstants.ABSOLUTE_UPPER_BOUND;

                int positionRelativeEval = lowerBound;

                Move bestMoveThisDepth = bestMove;

                MoveOrdering.GenerateMoveValues(boardPosition, moveValueList, moveList, moveCount, bestMove, CurrentSearchDepth);

                //Principal Variation Search. We'll try the first move first
                int attemptFirstMoveIndex = 0;
                Move attemptFirstMove = new Move();

                for (attemptFirstMoveIndex = 0; attemptFirstMoveIndex < moveCount; attemptFirstMoveIndex++)
                {
                    attemptFirstMove = MoveOrdering.GetNextMove(moveList, moveCount, moveValueList, attemptFirstMoveIndex);
                    if (boardPosition.IsLegal(attemptFirstMove) == true)
                    {
                        break;
                    }
                }

                //aspiration windows

                int upperDelta = 25;
                int lowerDelta = 25;

                AspirationLoop: 
                while (true)
                {
                    if (CurrentSearchDepth >= SearchConstants.ASPIRATION_WINDOWS_START_DEPTH)
                    {
                        TranspositionEntry transpositionEntry = TranspositionTable.GetTransposition(boardPosition.ZobristHash);
                        if (transpositionEntry.ZobristKey == boardPosition.ZobristHash)
                        {
                            int predictedScore = TranspositionTable.GetTransposition(boardPosition.ZobristHash).Eval;
                            lowerBound = predictedScore - lowerDelta;
                            upperBound = predictedScore + upperDelta;
                        } else
                        {
                            //must set bounds incase the root transposition is overwritten during the search 
                            lowerBound = EvaluationConstants.ABSOLUTE_LOWER_BOUND;
                            upperBound = EvaluationConstants.ABSOLUTE_UPPER_BOUND;
                        }
                    }

                    UnMove attemptFirstUnmove = boardPosition.MakeMove(attemptFirstMove);
                    positionRelativeEval = -GetEval(boardPosition, (byte)(CurrentSearchDepth - 1), -upperBound, -lowerBound);
                    boardPosition.UnMakeMove(attemptFirstUnmove);

                    if (SearchCancelled) return bestMoveThisDepth;

                    if (positionRelativeEval >= upperBound)
                    {
                        //increase upper window
                        upperDelta *= 2;
                        continue;
                    } else if (positionRelativeEval <= lowerBound)
                    {
                        lowerDelta *= 2;
                        continue;
                    }

                    if (positionRelativeEval > lowerBound)
                    {
                        //move gives better position!
                        bestMoveThisDepth = attemptFirstMove;
                        //the lower bound should be best opponent so far. Ignore moves that are worse since we want the best position possible
                        lowerBound = positionRelativeEval;
                    }
                    for (int i = attemptFirstMoveIndex + 1; i < moveCount; i++)
                    {
                        Move move = MoveOrdering.GetNextMove(moveList, moveCount, moveValueList, i);
                        if (boardPosition.IsLegal(move) == false)
                        {
                            continue;
                        }

                        //Principal Variation Search. Now we'll try all the moves with bounds -alpha - 1, alpha. If all values are less than or equal to alpha then we don't need a full search
                        UnMove unmove = boardPosition.MakeMove(move);
                        positionRelativeEval = -GetEval(boardPosition, (byte)(CurrentSearchDepth - 1), -lowerBound - 1, -lowerBound);

                        if (positionRelativeEval > lowerBound)
                        {
                            positionRelativeEval = -GetEval(boardPosition, (byte)(CurrentSearchDepth - 1), -upperBound, -lowerBound);
                        }  

                        boardPosition.UnMakeMove(unmove);
                        //since we return 0 when search is cancelled we must check that the eval is from a search that isn't cancelled
                        if (SearchCancelled == true)
                        {
                            //if we fix the previous best move as the first move then any changes would be "better" at the new depth,
                            //since we've realized the previous move wasn't as good as we thought it to be 
                            return bestMoveThisDepth;
                        }
                        if (positionRelativeEval >= upperBound)
                        {
                            //only possible if aspiration window
                            //re-search with this move as the best one
                            MoveOrdering.GenerateMoveValues(boardPosition, moveValueList, moveList, moveCount, move, CurrentSearchDepth);
                            upperDelta *= 2;
                            attemptFirstMove = MoveOrdering.GetNextMove(moveList, moveCount, moveValueList, 0);
                            attemptFirstMoveIndex = 0;

                            bestMoveThisDepth = move; //this move should be at least better than the old one
                            continue AspirationLoop;
                        } else if (positionRelativeEval > lowerBound)
                        {
                            //move gives better position!
                            bestMoveThisDepth = move;
                            //the lower bound should be best opponent so far. Ignore moves that are worse since we want the best position possible
                            lowerBound = positionRelativeEval;
                        }
                    }

                    //the search stayed within bounds and we can proceed as usual
                    break;
                }

                bestMove = bestMoveThisDepth;
                int NPS = (int)((long)EvaluatedPositions / (long)Math.Max(NPSStopWatch.ElapsedMilliseconds, 1) * 1000);

                if (lowerBound >= -EvaluationConstants.CHECKMATE_MINIMAL_EVAL)
                {
                    Console.WriteLine("info depth " + CurrentSearchDepth + " score mate " + Math.Ceiling((decimal)(-lowerBound - EvaluationConstants.CHECKMATE_BASE_EVAL)/2).ToString() + " nodes " + EvaluatedPositions + " nps " + NPS);
                } else if (lowerBound <= EvaluationConstants.CHECKMATE_MINIMAL_EVAL)
                {
                    Console.WriteLine("info depth " + CurrentSearchDepth + " score mate " + Math.Ceiling((decimal)(-lowerBound + EvaluationConstants.CHECKMATE_BASE_EVAL)/2).ToString() + " nodes " + EvaluatedPositions +" nps " + NPS);
                } else 
                {
                    Console.WriteLine("info depth " + CurrentSearchDepth + " score cp " + lowerBound.ToString() + " nodes " + EvaluatedPositions +" nps " + NPS); // + bestMove.GetText()
                }
                TranspositionTable.StorePosition(boardPosition.ZobristHash, bestMove, CurrentSearchDepth, lowerBound, NodeConstants.PV);
                CurrentSearchDepth++;
                if (CurrentSearchDepth == byte.MaxValue)
                {
                    return bestMove;
                }
            }
            return bestMove;
        }

        public static int GetEval(Position boardPosition, byte depth, int lowerBound, int upperBound)
        {
            TimeManager.CheckTime();

            if (SearchCancelled)
            {
                return 0;
            }
            if (boardPosition.FoundRepetition(boardPosition.ZobristHash) == true)
            {
                //draw by repetition
                return 0;
            }

            int depthFromRoot = CurrentSearchDepth - depth + 1;
            int positionRelativeEval = lowerBound;
            int originalLowerBound = lowerBound;
            Move predictedbestMove = new Move();

            ref TranspositionEntry entry = ref TranspositionTable.GetTransposition(boardPosition.ZobristHash);
            if (entry.ZobristKey == boardPosition.ZobristHash)
            {
                if (boardPosition.HalfMoveClock >= 100)
                {
                    if (boardPosition.CheckCount == 0)
                    {
                        return 0; // Either 50-move draw or stalemate
                    }

                    //position is either draw or mate
                    Span<Move> list = stackalloc Move[MoveGenConstants.MAX_POSSIBLE_LEGAL_MOVES];
                    Byte count = MoveGeneration.GenerateAllPseudoLegalMoves(boardPosition, list);

                    if (MoveOrdering.HasLegalMove(boardPosition, list, count) == true)
                    {
                        return 0;
                    } else
                    {
                        return EvaluationConstants.CHECKMATE_BASE_EVAL + depthFromRoot;
                    }
                } else
                {
                    TranspositionsUsed++;
                    int ttEval = entry.Eval;
                    if (ttEval > -EvaluationConstants.CHECKMATE_MINIMAL_EVAL)
                    {
                        ttEval -= depthFromRoot;
                    } else if (ttEval < EvaluationConstants.CHECKMATE_MINIMAL_EVAL)
                    {
                        ttEval += depthFromRoot;
                    }
                    if (entry.Depth >= depth && entry.NodeType == NodeConstants.PV)
                    {
                        return ttEval;
                    } else if (entry.Depth >= depth && entry.NodeType == NodeConstants.CUT && ttEval >= upperBound)
                    {
                        return ttEval;
                    } else if (entry.Depth >= depth && entry.NodeType == NodeConstants.ALL && ttEval <= lowerBound)
                    {
                        return ttEval;
                    } else
                    {
                        predictedbestMove = entry.BestMove;
                    }
                }
            }
            EvaluatedPositions++;
            Span<Move> moveList = stackalloc Move[MoveGenConstants.MAX_POSSIBLE_LEGAL_MOVES];
            Byte moveCount = MoveGeneration.GenerateAllPseudoLegalMoves(boardPosition, moveList);

            bool hasLegalMove = false;
            //fix at some point
            Move bestMove = new Move();

            Span<int> moveValueList = stackalloc int[moveCount];
            MoveOrdering.GenerateMoveValues(boardPosition, moveValueList, moveList, moveCount, predictedbestMove, depthFromRoot);

            int bestRelativeEval = EvaluationConstants.ABSOLUTE_LOWER_BOUND;
            //Principal Variation Search. We'll try the first move first
            ushort attemptFirstMoveIndex = 0;
            Move attemptFirstMove = new Move();

            for (attemptFirstMoveIndex = 0; attemptFirstMoveIndex < moveCount; attemptFirstMoveIndex++)
            {
                attemptFirstMove = MoveOrdering.GetNextMove(moveList, moveCount, moveValueList, attemptFirstMoveIndex);
                if (boardPosition.IsLegal(attemptFirstMove) == true)
                {
                    hasLegalMove = true;
                    break;
                }
            }
            if (hasLegalMove == false)
            {
                if (boardPosition.CheckCount == 0)
                {
                    //stalemate
                    return 0;
                } else
                {
                    //checkmate
                    return EvaluationConstants.CHECKMATE_BASE_EVAL + depthFromRoot;
                }
            }
            if (boardPosition.HalfMoveClock >= 100)
            {
                //50 move rule triggered
                return 0;
            }
            if (depth == 0)
            {
                return SearchCaptures(boardPosition, lowerBound, upperBound);
            }

            UnMove attemptFirstUnmove = boardPosition.MakeMove(attemptFirstMove);
            positionRelativeEval = -GetEval(boardPosition, (byte)(depth - 1), -upperBound, -lowerBound);
            boardPosition.UnMakeMove(attemptFirstUnmove);

            if (SearchCancelled)
                {
                    return 0;
                }
            if (positionRelativeEval >= upperBound)
            {
                int cutNodeStoreEval = positionRelativeEval;

                // Adjust score before storing if it's checkmate
                if (cutNodeStoreEval > -EvaluationConstants.CHECKMATE_MINIMAL_EVAL)
                {
                    cutNodeStoreEval += depthFromRoot;
                } else if (cutNodeStoreEval < EvaluationConstants.CHECKMATE_MINIMAL_EVAL)
                {
                    cutNodeStoreEval -= depthFromRoot;
                }
                TranspositionTable.StorePosition(boardPosition.ZobristHash, attemptFirstMove, depth, cutNodeStoreEval, NodeConstants.CUT);
                KillerMoves.AddMove(attemptFirstMove, depthFromRoot);
                return positionRelativeEval;
            } else if (positionRelativeEval >= lowerBound)
            {
                //the lower bound should be best opponent so far. Ignore moves that are worse since we want the best position possible
                lowerBound = positionRelativeEval;
            }
            bestRelativeEval = positionRelativeEval;
            bestMove = attemptFirstMove;
            //check to see if we can use futility pruning
            bool futilityPruningPossible = true;

            if (boardPosition.CheckCount >0 || lowerBound <= EvaluationConstants.CHECKMATE_MINIMAL_EVAL || upperBound >= -EvaluationConstants.CHECKMATE_BASE_EVAL)
            {
                futilityPruningPossible = false;
            }
            for (int i = attemptFirstMoveIndex + 1; i < moveCount; i++)
            {
                Move move = MoveOrdering.GetNextMove(moveList, moveCount, moveValueList, i);
                if (boardPosition.IsLegal(move) == false)
                {
                    continue;
                }
                hasLegalMove = true;
                UnMove unmove = boardPosition.MakeMove(move);

                //futility pruning
                /*if (futilityPruningPossible && -Evaluation.GetRelativeEvaluation(boardPosition) < (lowerBound - 300) && boardPosition.CheckCount == 0 && (move.MoveInfo & 4) != 4)
                {
                    boardPosition.UnMakeMove(unmove);
                    continue;
                } */

                //Principal Variation Search
                positionRelativeEval = -GetEval(boardPosition, (byte)(depth - 1), -lowerBound - 1, -lowerBound);

                //limits aren't hard, thus there's a chance the evaluation breaks the upperbound
                if (positionRelativeEval > lowerBound && positionRelativeEval < upperBound)
                {
                    //needs research
                    positionRelativeEval = -GetEval(boardPosition, (byte)(depth - 1), -upperBound, -lowerBound);
                }
                boardPosition.UnMakeMove(unmove);

                if (SearchCancelled)
                {
                    return 0;
                }

                if (positionRelativeEval >= upperBound)
                {
                    int cutNodeStoreEval = positionRelativeEval;

                    // Adjust score before storing if it's checkmate
                    if (cutNodeStoreEval > -EvaluationConstants.CHECKMATE_MINIMAL_EVAL)
                    {
                        cutNodeStoreEval += depthFromRoot;
                    } else if (cutNodeStoreEval < EvaluationConstants.CHECKMATE_MINIMAL_EVAL)
                    {
                        cutNodeStoreEval -= depthFromRoot;
                    }

                    TranspositionTable.StorePosition(boardPosition.ZobristHash, move, depth, cutNodeStoreEval, NodeConstants.CUT);
                    KillerMoves.AddMove(move, depthFromRoot);
                    return positionRelativeEval;
                } else if (positionRelativeEval > bestRelativeEval)
                {
                    //move gives better position!
                    bestMove = move;
                    bestRelativeEval = positionRelativeEval;
                    
                }
                if (positionRelativeEval > lowerBound)
                {
                    lowerBound = positionRelativeEval;
                }
            }
            int pvNodeStoreEval = bestRelativeEval;

            // Adjust score before storing if it's checkmate
            if (pvNodeStoreEval > -EvaluationConstants.CHECKMATE_MINIMAL_EVAL)
            {
                pvNodeStoreEval += depthFromRoot;
            } else if (pvNodeStoreEval < EvaluationConstants.CHECKMATE_MINIMAL_EVAL)
            {
                pvNodeStoreEval -= depthFromRoot;
            }

            if (bestRelativeEval > originalLowerBound)
            {
                TranspositionTable.StorePosition(boardPosition.ZobristHash, bestMove, depth, pvNodeStoreEval, NodeConstants.PV);
            } else
            {
                //no move is higher than lower bound. Thus this is an all-node
                TranspositionTable.StorePosition(boardPosition.ZobristHash, bestMove, depth, pvNodeStoreEval, NodeConstants.ALL);
            }
            return bestRelativeEval;
            //the position's evaluation is going the be the result of the best move the opponent can make
        }
        public static int SearchCaptures(Position boardPosition, int lowerBound, int upperBound)
        {
            if (boardPosition.HalfMoveClock >= 100)
            {
                //50 move rule triggered
                return 0;
            }
            TimeManager.CheckTime();

            if (SearchCancelled)
            {
                return 0;
            }

            int positionEvaluation = Evaluation.GetRelativeEvaluation(boardPosition);
            EvaluatedPositions++;

            //null move observatrion
            if (positionEvaluation >= upperBound) {
                return positionEvaluation; } //position is too good. Opponent will avoid

            Span<Move> moveList = stackalloc Move[MoveGenConstants.MAX_POSSIBLE_LEGAL_MOVES];
            Byte moveCount = MoveGeneration.GenerateAllPseudoLegalMoves(boardPosition, moveList, true);

            if (moveCount == 0)
            {
                return positionEvaluation;
            }

            Span<int> moveValueList = stackalloc int[moveCount];
            MoveOrdering.GenerateMoveValues(boardPosition, moveValueList, moveList, moveCount, new Move(), 100);

            bool foundLegalMove = false;

            //not all captures are forced, we only want to look at those which lead to a better position. Assume that the base evaluation is the evaluation of a "quiet" move
            //null move observation
            lowerBound = Math.Max(lowerBound, positionEvaluation);
            int bestRelativeEval = positionEvaluation;
            
            for (int i = 0; i < moveCount; i++)
            {
                Move move = MoveOrdering.GetNextMove(moveList, moveCount, moveValueList, i);
                //delta pruning
                ushort positionEvalIncrease = Evaluation.PieceTypeToPieceValue[PieceHelper.GetPieceWithoutColor(boardPosition.UshortBoard[move.EndPos])];
                if ((move.MoveInfo & 8) == 8)
                {
                    //promotion add promotion value 
                    positionEvalIncrease += Evaluation.PieceTypeToPieceValue[Piece.QUEEN];
                }

                if (positionEvaluation + positionEvalIncrease + SearchConstants.DELTA_PRUNING_SAFETY_MARGIN < lowerBound)
                {
                    //even after capture this position is still not good enough, ignore this move
                    continue;
                }
                if (boardPosition.IsLegal(move) == false)
                {
                    continue;
                } else
                {
                    foundLegalMove = true;
                }

                UnMove unmove = boardPosition.MakeMove(move);
                int eval = -SearchCaptures(boardPosition, -upperBound, -lowerBound);
                boardPosition.UnMakeMove(unmove);

                if (SearchCancelled == true)
                {
                    return 0;
                }

                if (eval >= upperBound)
                {
                    return eval;
                } else if (eval > bestRelativeEval)
                {
                    bestRelativeEval = eval;
                }
                if (eval > lowerBound)
                {
                    lowerBound = eval;
                }
            }
            if (foundLegalMove == false)
            {
                return positionEvaluation;
            }
            return bestRelativeEval;
        }
        public static void CancelSearch()
        {
            SearchCancelled = true;
        }

    }
}