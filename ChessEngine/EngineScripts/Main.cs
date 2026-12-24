using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace TOML
{
    public class Main
    {


        public static Position position;
        // Start is called before the first frame update
        public static void Start()
        {
            PrecomputedInfo.PrecomputeInfo();
            ZobristHashing.GeneratePseudoRandomNumbers();
            Console.WriteLine("engine ready");

        }
        public static void SetupPosition(string fenString)
        {
            position = new Position(fenString);
        }
        public static Move BeginSearch()
        {
            int time = TimeManager.GetTime(position);
            return Search.BeginSearch(position, time);
        }
    }
}


