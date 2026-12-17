using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace EnvironmentProbe
{
    /// <summary>Appends test results to a file (read later through Device Portal) and keeps the last lines.</summary>
    internal sealed class ProbeLog
    {
        private const int LinesShown = 7;

        private readonly string path;
        private readonly List<string> recent = new List<string>();

        public ProbeLog(string path)
        {
            this.path = path;
        }

        public string Recent => string.Join("\n", recent);

        public void Add(string line)
        {
            Debug.Log("[Probe] " + line);
            try
            {
                File.AppendAllText(path, $"{DateTime.Now:HH:mm:ss} {line}\n");
            }
            catch (IOException exception)
            {
                Debug.LogWarning(exception.Message);
            }

            recent.Add(line);
            if (recent.Count > LinesShown)
            {
                recent.RemoveAt(0);
            }
        }
    }
}
