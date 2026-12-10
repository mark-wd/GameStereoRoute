// SPDX-License-Identifier: MPL-2.0
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace GameStereoRoute
{
    internal sealed class Devices
    {
        internal readonly List<Endpoint> Outputs = Audio.List(Flow.Playback);
        internal readonly List<Endpoint> Inputs = Audio.List(Flow.Recording);

        internal static Endpoint Find(IEnumerable<Endpoint> items, string id)
        {
            return items.FirstOrDefault(e => Audio.Same(e.Id, id));
        }

        // A headset's hands-free output is the mono one this app exists to avoid, so it is never offered for game audio.
        internal IEnumerable<Endpoint> GameOutputs
        {
            get { return Outputs.Where(e => !e.HandsFree); }
        }

        // The endpoints that do not belong to the same physical device as the game output.
        internal static IEnumerable<Endpoint> Separate(IEnumerable<Endpoint> items, Endpoint game)
        {
            return items.Where(e => !e.SharesDevice(game));
        }

        internal bool Valid(Choices choices)
        {
            var game = Find(GameOutputs, choices.Game);
            if (game == null) return false;
            if (Find(Separate(Outputs, game), choices.Chat) == null) return false;
            // With no microphone connected, only the playback devices are routed.
            if (Inputs.Count == 0) return choices.Mic == "";
            return Find(Separate(Inputs, game), choices.Mic) != null;
        }
    }

    internal static class Storage
    {
        static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GameStereoRoute");
        internal static readonly string ChoicesFile = Path.Combine(Folder, "devices.txt");
        internal static readonly string RecoveryFile = Path.Combine(Folder, "restore.txt");

        // Writes a temporary file and swaps it in, so a crash cannot leave a half-written file.
        internal static void Save(string path, IEnumerable<string> lines)
        {
            Directory.CreateDirectory(Folder);
            string temp = Path.Combine(Folder, Path.GetRandomFileName());
            try
            {
                File.WriteAllLines(temp, lines);
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }

    // The device ids picked in the window. devices.txt stores them one per line, in this order.
    internal sealed class Choices
    {
        internal string Game = "", Chat = "", Mic = "";

        // Returns empty choices when nothing usable is saved.
        internal static Choices Load()
        {
            var choices = new Choices();
            if (!File.Exists(Storage.ChoicesFile)) return choices;
            string[] lines = File.ReadAllLines(Storage.ChoicesFile);
            if (lines.Length != 3) return choices;
            choices.Game = lines[0];
            choices.Chat = lines[1];
            choices.Mic = lines[2];
            return choices;
        }

        internal void Save()
        {
            Storage.Save(Storage.ChoicesFile, new[] { Game, Chat, Mic });
        }
    }

    internal sealed class Routing
    {
        // Windows keeps one default device per direction and role. A slot is one of those defaults.
        struct Slot
        {
            internal readonly Flow Flow;
            internal readonly Role Role;
            internal Slot(Flow flow, Role role) { Flow = flow; Role = role; }
        }

        // The defaults this app manages, in the order restore.txt stores them.
        // The ordinary recording default is not listed because routing leaves it alone.
        static readonly Slot[] Slots =
        {
            new Slot(Flow.Playback, Role.Console),
            new Slot(Flow.Playback, Role.Multimedia),
            new Slot(Flow.Playback, Role.Communications),
            new Slot(Flow.Recording, Role.Communications)
        };

        // The id of the slot's current default device, or "" when Windows has none.
        static string Current(Slot slot) { return Audio.Default(slot.Flow, slot.Role) ?? ""; }

        // True when every slot's default is the wanted device. A null entry accepts any device.
        static bool AreCurrent(string[] wanted)
        {
            for (int i = 0; i < Slots.Length; i++)
                if (wanted[i] != null && !Audio.Same(Current(Slots[i]), wanted[i])) return false;
            return true;
        }

        // Windows can take a moment to report a default that was just set.
        static bool WaitFor(Func<bool> match)
        {
            for (int i = 0; i < 20; i++)
            {
                if (match()) return true;
                Thread.Sleep(100);
            }
            return match();
        }

        // The device wanted in each slot, parallel to Slots. The microphone entry is "" when none is connected.
        readonly string[] target;

        internal Routing(Choices choices)
        {
            target = new[] { choices.Game, choices.Game, choices.Chat, choices.Mic };
        }

        internal bool Matches() { return AreCurrent(target); }

        internal bool Apply()
        {
            // Setting one playback role can move the other, so every original is read before the first write.
            string[] originals = Slots.Select(Current).ToArray();

            // A slot is empty on both sides only when no microphone is connected.
            // Empty on one side means the devices changed after the choices were validated.
            for (int i = 0; i < Slots.Length; i++)
                if ((originals[i] == "") != (target[i] == "")) return false;

            if (Matches()) return true;
            Storage.Save(Storage.RecoveryFile, originals.Concat(target));
            for (int i = 0; i < Slots.Length; i++)
                if (target[i] != "" && !Audio.Same(Current(Slots[i]), target[i])) Audio.Set(target[i], Slots[i].Role);
            return WaitFor(Matches);
        }

        // Puts back every default that routing changed and that still points at the routed device.
        // Returns true once restore.txt is no longer needed. Returns false and keeps the file while a default cannot be restored yet.
        internal static bool Restore()
        {
            if (!File.Exists(Storage.RecoveryFile)) return true;

            // restore.txt holds the original device of every slot, followed by the device routing set for every slot.
            string[] lines = File.ReadAllLines(Storage.RecoveryFile);
            if (lines.Length != 2 * Slots.Length) return false;

            var devices = new Devices();
            // Restoring one playback role can move the other, so the decisions use a snapshot taken before the first write.
            string[] current = Slots.Select(Current).ToArray();
            var restore = new string[Slots.Length];   // the device to put back in each slot, or null to leave the slot alone
            bool pending = false;                     // a slot cannot be restored yet, so the file has to stay

            for (int i = 0; i < Slots.Length; i++)
            {
                string original = lines[i], routed = lines[i + Slots.Length];
                bool recording = Slots[i].Flow == Flow.Recording;

                if (original == "" && routed == "" && recording) continue;   // no microphone was connected
                if (original == "" || routed == "") return false;            // the file is malformed
                if (Audio.Same(original, routed)) continue;                  // routing did not change this slot
                if (current[i] == "") { pending = true; continue; }          // no device is connected right now
                if (!Audio.Same(current[i], routed)) continue;               // the user picked another device since, so keep it

                var connected = recording ? devices.Inputs : devices.Outputs;
                if (Devices.Find(connected, original) == null) { pending = true; continue; }   // the original device is disconnected
                restore[i] = original;
            }

            for (int i = 0; i < Slots.Length; i++)
            {
                if (restore[i] == null || Audio.Same(Current(Slots[i]), restore[i])) continue;
                try { Audio.Set(restore[i], Slots[i].Role); }
                catch (COMException) { pending = true; }
            }

            if (pending || !WaitFor(() => AreCurrent(restore))) return false;
            File.Delete(Storage.RecoveryFile);
            return true;
        }
    }
}
