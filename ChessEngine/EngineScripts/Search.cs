using Microsoft.VisualBasic;
using System.Diagnostics;
using System.Runtime.CompilerServices;



namespace TOML
{
    [SkipLocalsInit]
    public class Search
    {
        public static int EvaluatedPositions = 0;
        public static int TranspositionsUsed = 0;
        public static bool SearchCancelled = false;
        public static Stopwatch NPSStopWatch = new Stopwatch();
        static byte CurrentSearchDepth = 1;
        static Move[] PVMoves = new Move[Byte.MaxValue];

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

            int bestEval = EvaluationConstants.ABSOLUTE_LOWER_BOUND;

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
                    Logging.LogSearch(CurrentSearchDepth, 0, EvaluatedPositions, NPSStopWatch.ElapsedMilliseconds);
                    return new Move();
                } else
                {
                    //checkmate
                    Logging.LogSearch(CurrentSearchDepth, EvaluationConstants.CHECKMATE_BASE_EVAL, EvaluatedPositions, NPSStopWatch.ElapsedMilliseconds);
                    return new Move();
                }
            }
            //iterative deepening
            while (SearchCancelled == false)
            {

                bestEval = SearchRoot(boardPosition, ref bestMove, bestEval, moveList, moveCount, CurrentSearchDepth);

                if (SearchCancelled) { return bestMove; }

                Logging.LogSearch(CurrentSearchDepth, bestEval, EvaluatedPositions, NPSStopWatch.ElapsedMilliseconds);

                int storedEval = TranspositionTable.ConvertToTTScore(bestEval, CurrentSearchDepth);
                TranspositionTable.StorePosition(boardPosition.ZobristHash, bestMove, CurrentSearchDepth, storedEval, NodeConstants.PV);

                CurrentSearchDepth++;
                if (CurrentSearchDepth == byte.MaxValue)
                {
                    return bestMove;
                }
            }
            return bestMove;
        }
        public static int SearchRoot(Position boardPosition, ref Move bestMove, int bestMoveEval, Span<Move> moves, byte moveCount, byte depth)
        {
            int upperDelta = 25;
            int lowerDelta = 25;

            int upperBound = EvaluationConstants.ABSOLUTE_UPPER_BOUND;
            int lowerBound = EvaluationConstants.ABSOLUTE_LOWER_BOUND;

            int positionRelativeEval;
            Span<int> moveValueList = stackalloc int[moveCount];

            //will place bestMove at index 0 if it exists
            MoveOrdering.GenerateMoveValues(boardPosition, moveValueList, moves, moveCount, bestMove, CurrentSearchDepth);

            Move attemptFirstMove = MoveOrdering.GetNextMove(moves, moveCount, moveValueList, 0);

            AspirationLoop:
            while (true)
            {
                if (depth >= SearchConstants.ASPIRATION_WINDOWS_START_DEPTH)
                {
                    upperBound = bestMoveEval + upperDelta;
                    lowerBound = bestMoveEval - lowerDelta;
                }

                UnMove attemptFirstUnmove = boardPosition.MakeMove(attemptFirstMove);
                positionRelativeEval = -GetEval(boardPosition, (byte)(CurrentSearchDepth - 1), -upperBound, -lowerBound);
                boardPosition.UnMakeMove(attemptFirstUnmove);

                if (SearchCancelled) return positionRelativeEval;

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

                //the lower bound should be best opponent so far. Ignore moves that are worse since we want the best position possible
                lowerBound = positionRelativeEval;
                bestMoveEval = positionRelativeEval;

                for (int i = 1; i < moveCount; i++)
                {
                    Move move = MoveOrdering.GetNextMove(moves, moveCount, moveValueList, i);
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
                        return bestMoveEval;
                    }
                    if (positionRelativeEval >= upperBound)
                    {
                        //only possible if aspiration window
                        //re-search with this move as the best one
                        MoveOrdering.GenerateMoveValues(boardPosition, moveValueList, moves, moveCount, move, CurrentSearchDepth);
                        upperDelta *= 2;
                        attemptFirstMove = MoveOrdering.GetNextMove(moves, moveCount, moveValueList, 0);
                        bestMove = move;

                        continue AspirationLoop;
                    } else if (positionRelativeEval > lowerBound)
                    {
                        //move gives better position!
                        bestMove = move;
                        //the lower bound should be best opponent so far. Ignore moves that are worse since we want the best position possible
                        lowerBound = positionRelativeEval;
                        bestMoveEval = positionRelativeEval;
                    }
                }

                //the search stayed within bounds and we can proceed as usual
                return bestMoveEval;
            }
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
                TranspositionsUsed++;
                int ttEval = TranspositionTable.ConvertFromTTScore(entry.Eval, depthFromRoot);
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

            if (depth == 0)
            {
                return SearchCaptures(boardPosition, lowerBound, upperBound);
            }

            //null move pruning

            boardPosition.UpdatePositionStats();
            if (boardPosition.CheckCount == 0 && boardPosition.IsPawnEndGame() == false)
            {
                UnMove unMove = boardPosition.MakeNullMove();
                int relativeEval = -GetEval(boardPosition, (byte)Math.Max(0, (int)depth - 1 - SearchConstants.NULL_MOVE_PRUNING_REDUCTION), -upperBound, -upperBound + 1);
                boardPosition.UnMakeNullMove(unMove);
                if (relativeEval >= upperBound)
                {
                    //null move obvservation, since this breaks upper bound we can perform a beta cutoff
                    
                    //don't return mate's found by null move observation
                    if (Math.Abs(relativeEval) >= -EvaluationConstants.CHECKMATE_MINIMAL_EVAL)
                    {
                        relativeEval = upperBound;
                    }
                    return relativeEval;
                }
            } 

            //reverse futility pruning
            //prunes only on pre frontier and frontier nodes
            if (depth <= 2 && boardPosition.CheckCount == 0 && IsPVNode(lowerBound, upperBound) == false && (predictedbestMove.IsNull == true || predictedbestMove.IsCapture == false))
            {
                int staticEval = Evaluation.GetRelativeEvaluation(boardPosition);
                int margin = depth * SearchConstants.REVERSE_FUTILITY_PRUNING_MARGIN_PER_DEPTH;

                if (staticEval >= upperBound + margin && Math.Abs(staticEval) < -EvaluationConstants.CHECKMATE_MINIMAL_EVAL)
                {
                    //arbitray estimation of the pos eval
                    return (staticEval + upperBound) / 2;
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
            int legalMovesSearched = 0;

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
            if (boardPosition.HalfMoveClock == 100)
            {
                //50 move rule triggered
                return 0;
            }

            UnMove attemptFirstUnmove = boardPosition.MakeMove(attemptFirstMove);
            positionRelativeEval = -GetEval(boardPosition, (byte)(depth - 1), -upperBound, -lowerBound);
            boardPosition.UnMakeMove(attemptFirstUnmove);
            legalMovesSearched++;

            if (SearchCancelled)
                {
                    return 0;
                }
            if (positionRelativeEval >= upperBound)
            {
                // Adjust score before storing if it's checkmate
                int cutNodeStoreEval = TranspositionTable.ConvertToTTScore(positionRelativeEval, depthFromRoot);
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

                //LMR
                byte effectiveSearchDepth = (byte)(depth - 1);
                if (depth > 2 && legalMovesSearched > 5)
                {
                    effectiveSearchDepth--;
                    if (legalMovesSearched > 12)
                    {
                        effectiveSearchDepth--;
                    }
                }


                //PVS
                positionRelativeEval = -GetEval(boardPosition, effectiveSearchDepth, -lowerBound - 1, -lowerBound);


                //needs research
                if (positionRelativeEval >= upperBound)
                {
                    positionRelativeEval = -GetEval(boardPosition, (byte)(depth - 1), -lowerBound - 1, -lowerBound);
                }

                //limits aren't hard, thus there's a chance the evaluation breaks the upperbound
                if (positionRelativeEval > lowerBound && positionRelativeEval < upperBound)
                {
                    //needs research
                    positionRelativeEval = -GetEval(boardPosition, (byte)(depth - 1), -upperBound, -lowerBound);
                }
                boardPosition.UnMakeMove(unmove);
                legalMovesSearched++;

                if (SearchCancelled)
                {
                    return 0;
                }

                if (positionRelativeEval >= upperBound)
                {
                    // Adjust score before storing if it's checkmate
                    int cutNodeStoreEval = TranspositionTable.ConvertToTTScore(positionRelativeEval, depthFromRoot);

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
            // Adjust score before storing if it's checkmate
            int pvNodeStoreEval = TranspositionTable.ConvertToTTScore(bestRelativeEval, depthFromRoot);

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
            if (boardPosition.HalfMoveClock == 100)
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

        public static bool IsPVNode(int alpha, int beta)
        {
            return (beta - alpha > 1);
        }
    }
}