
using TOML;

namespace TOML
{
    public class Logging
    {
        public static void LogSearch(byte depth, int eval, int nodes, long elapsedTime)
        {
            int NPS = (int)((long)nodes / (long)Math.Max(elapsedTime, 1) * 1000);
            if (eval >= -EvaluationConstants.CHECKMATE_MINIMAL_EVAL)
            {
                Console.WriteLine("info depth " + depth + " score mate " + Math.Ceiling((decimal)(-eval - EvaluationConstants.CHECKMATE_BASE_EVAL) / 2).ToString() + " nodes " + nodes + " nps " + NPS);
            } else if (eval <= EvaluationConstants.CHECKMATE_MINIMAL_EVAL)
            {
                Console.WriteLine("info depth " + depth + " score mate " + Math.Ceiling((decimal)(-eval + EvaluationConstants.CHECKMATE_BASE_EVAL) / 2).ToString() + " nodes " + nodes + " nps " + NPS);
            } else
            {
                Console.WriteLine("info depth " + depth + " score cp " + eval.ToString() + " nodes " + nodes + " nps " + NPS); // + bestMove.GetText()
            }
        }
    }
}
