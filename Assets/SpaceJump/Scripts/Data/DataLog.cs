using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using SpaceJump.Game;
using UnityEngine;

namespace SpaceJump.Data
{
    /// <summary>
    /// Writes every run into three tables in a folder of the user's documents, for studying the
    /// children's skipping afterwards: runs.csv (a row a run), events.csv (a row an event) and
    /// jumps.csv (a row a jump). The files only grow; they are copied off the computer by hand.
    /// Nothing is sent anywhere.
    /// </summary>
    public static class DataLog
    {
        /// <summary>Runs played in the Unity Editor are trials of the game, and are kept apart from the children's.</summary>
        public static string Folder => Application.isEditor
            ? Path.Combine(Application.persistentDataPath, "EditorData")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "太空跳跳隊資料");

        const string Readme = @"太空跳跳隊：每一局的資料

三個檔案，都是 CSV（UTF-8），每玩一局就往下加幾列。用 Excel 或 Python 都能開。
每一列開頭都是 run_id（這一局）、station（這台電腦的代號）、player（小朋友的編號）。
不同電腦的檔案可以直接接在一起；同一個小朋友 = station 和 player 都一樣。

runs.csv　一局一列
  date 日期時間、level 關卡、input 輸入（rope 跳繩／keyboard 鍵盤）、finished 有沒有玩到結束（0 是中途離開）
  seconds 玩了幾秒、jumps 跳幾下、score 分數、stars 星數、waves 無盡宇宙飛過幾波
  events_total / events_ok 事件數與成功數
  pace_per_min 連續跳時每分鐘幾下、steadiness 穩定度 0–100、longest_run 最長連跳、breaks 中斷次數
  fade_percent 最後三分之一比最前三分之一快慢幾 %（負的是變慢；fade_known = 0 表示跳太少算不出來）
  jump / stop / run / sprint / rhythm 的 tries、ok：五種動作各出現幾次、成功幾次
  空白 = 跳得太少，算不出來

events.csv　一個事件一列
  type 事件種類、skill 屬於哪種動作、start_s 出現的時間、window_start_s / window_end_s 判定的時間範圍（都是關卡開始後的秒數）
  target / progress 要跳幾下、跳了幾下；beats / beats_hit 節奏隕石群有幾顆、擊碎幾顆
  level_part 出現在關卡的哪裡（0–1）、unevenness 當時最近幾下跳得多不均勻（0–1）、skipping 當時是不是正在跳
  resolved 0 = 這個事件還沒結束就離開了、success 1 = 成功

jumps.csv　每跳一下一列
  n 第幾下、time_s 關卡開始後的秒數（跳繩約每 0.1 秒回報一次，所以有 ±0.1 秒左右的誤差）
";

        public static void Write(string station, string player, string input, bool finished, double seconds, int waves,
            int eventsTotal, int eventsOk, SessionStats stats, IReadOnlyList<EventRecord> events, IReadOnlyList<double> takeOffs)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                string readme = Path.Combine(Folder, "說明.txt");
                if (!File.Exists(readme)) File.WriteAllText(readme, Readme, new UTF8Encoding(true));
                string run = station + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + player;
                string key = run + "," + station + "," + player;
                Append("runs", run, DataRows.RunsHeader, new List<string> { DataRows.Run(key, input, finished, seconds, waves, eventsTotal, eventsOk, stats, Application.version) });
                Append("events", run, DataRows.EventsHeader, DataRows.Events(key, events));
                Append("jumps", run, DataRows.JumpsHeader, DataRows.Jumps(key, takeOffs));
            }
            catch (Exception e)
            {
                Debug.LogWarning("Could not write the run's data: " + e.Message);
            }
        }

        // Add rows to a table. If it cannot be written (open in a spreadsheet, say), the rows go
        // into a file of their own beside it, so that the run is not lost.
        static void Append(string table, string run, string header, List<string> rows)
        {
            if (rows.Count == 0) return;
            string path = Path.Combine(Folder, table + ".csv");
            try
            {
                Put(path, header, rows);
            }
            catch (IOException)
            {
                Put(Path.Combine(Folder, table + "_" + run + ".csv"), header, rows);
            }
        }

        static void Put(string path, string header, List<string> rows)
        {
            bool fresh = !File.Exists(path);
            using (var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(fresh)))   // the mark at the start lets a spreadsheet read it as UTF-8
            {
                if (fresh) writer.WriteLine(header);
                foreach (string row in rows) writer.WriteLine(row);
            }
        }
    }
}
