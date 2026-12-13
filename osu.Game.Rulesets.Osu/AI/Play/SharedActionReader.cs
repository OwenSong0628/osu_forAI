// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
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
        public byte RestartRequest;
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
        public OsuActionData Read()
        {
            var actionData = tripleBuffer.TryReadLatest(out _, out ReadOnlySpan<byte> span) ?
                    MemoryMarshal.Read<ActionData>(span) : new ActionData();

            var action = new List<OsuAction>();

            if (actionData.K1 != 0)
                action.Add(OsuAction.LeftButton);
            if (actionData.K2 != 0)
                action.Add(OsuAction.RightButton);

            return new OsuActionData
            {
                CursorPosition = new Vector2(
                    Math.Clamp(actionData.CursorX * 256 + 256, 0, 512),
                    Math.Clamp(actionData.CursorY * 192 + 192, 0, 384)
                ),
                OsuActions = action
            };
        }
    }

}
