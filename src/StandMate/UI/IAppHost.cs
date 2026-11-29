using System;
using System.Collections.Generic;
using StandMate.Core;

namespace StandMate.UI
{
    /// <summary>What the settings window needs from the running app.</summary>
    internal interface IAppHost
    {
        Settings Settings { get; }
        IReadOnlyList<Mate> Mates { get; }
        Mate ActiveMate { get; }

        /// <summary>Persist settings; when the schedule changed, restart the current phase with it.</summary>
        void SettingsChanged(bool scheduleChanged);

        void SetActiveMate(string id);
        void ReloadMates();
        /// <summary>
        /// Shows a cue as its popup would. <paramref name="repeat"/>: replay the sound as the "repeat the sound" setting
        /// says, like the real reminder (break starts don't repeat).
        /// </summary>
        void Preview(Cue cue, bool repeat = true);
        void StartPlacement(Action done);
        void TestSound(string path);
        string StatusText();

        /// <summary>"Check for updates" state, shared so it survives the settings window being closed.</summary>
        UpdateController Updater { get; }

        /// <summary>The desk height sensor: live readings, and asking for them while a window shows them.</summary>
        SensorController Sensor { get; }

        /// <summary>Stats: what's recorded, and deleting it.</summary>
        StatsRecorder Stats { get; }
    }
}
