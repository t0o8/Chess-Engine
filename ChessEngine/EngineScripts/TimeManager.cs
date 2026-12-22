using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Diagnostics;

namespace TOML
{
    static class TimeManager
    {
        public static int WhiteTime = 0;
        public static int BlackTime = 0;
        public static int WhiteInc = 0;
        public static int BlackInc = 0;
        public static int SearchTime = 0;

        static Stopwatch stopWatch = new Stopwatch();
        static int Counter;
        static int TimeLimit;

        public static int GetTime(Position position)
        {
            if (SearchTime != 0)
            {
                return (SearchTime * 100) / 95;
            } else
            {
                if (position.ActiveColor == Piece.WHITE)
                {
                    Console.WriteLine((WhiteTime / 20) + (WhiteInc / 2));
                    return (WhiteTime / 20) + (WhiteInc / 2);
                } else
                {
                    return (BlackTime / 20) + (BlackInc / 2);
                }
            }
        }
        public static void SetTimeLimit(int timeLimit)
        {
            TimeLimit = timeLimit;
        }
        public static void StartStopWatch()
        {
            stopWatch.Restart();
        }
        public static void ResetTimes()
        {
            WhiteTime = 0;
            BlackTime = 0;
            WhiteInc = 0;
            BlackInc = 0;
            SearchTime = 0;
        }
        public static void CheckTime()
        {
            Counter++;
            if ((Counter & 2047) == 2047) {
                Counter = 0;
                if (stopWatch.ElapsedMilliseconds >= TimeLimit)
                {
                    Search.CancelSearch();
                }
            }
        }
    }
}
