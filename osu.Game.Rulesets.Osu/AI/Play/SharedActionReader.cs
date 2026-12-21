// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using osu.Framework.Logging;
using osuTK;

namespace osu.Game.Rulesets.Osu.AI.Play
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct ActionData
    {
        public float CursorX;
        public float CursorY;

        public byte K1;
        public byte K2;
    }
    public struct OsuActionData
    {
        public Vector2 CursorPosition;
        public List<OsuAction> OsuActions;
    }

    public class SharedActionReader
    {
        private TripleBuffer tripleBuffer;

        public SharedActionReader(string name = "osu_action")
        {
            int size = Marshal.SizeOf<ActionData>();

            tripleBuffer = new TripleBuffer(name, size);
        }
        public bool TryRead(out OsuActionData osuActionData)
        {
            bool success = tripleBuffer.TryReadLatest(out long frameID, out var span);

            var actionData = success ? MemoryMarshal.Read<ActionData>(span) : new ActionData();

            Logger.Log(
                $"Frame={frameID} " +
                $"X={actionData.CursorX}, Y={actionData.CursorY}, " +
                $"K1={actionData.K1}, K2={actionData.K2}"
            );

            var action = new List<OsuAction>();

            if (actionData.K1 != 0)
                action.Add(OsuAction.LeftButton);
            if (actionData.K2 != 0)
                action.Add(OsuAction.RightButton);

            osuActionData = new OsuActionData
            {
                CursorPosition = new Vector2(
                    Math.Clamp(actionData.CursorX * 256 + 256, 0, 512),
                    Math.Clamp(actionData.CursorY * 192 + 192, 0, 384)
                ),
                OsuActions = action
            };
            return success;
        }
    }

}
