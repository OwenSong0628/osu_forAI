// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using osu.Game.Input.Handlers;
using osu.Framework.Input.StateChanges;
using osu.Framework.Logging;
using osu.Framework.Bindables;
using System;


namespace osu.Game.Rulesets.Osu.AI.Play
{
    public class OsuAIInputHandler : AIInputHandler
    {
        private readonly SharedActionReader memory;
        private Bindable<long> inputCollectID = new();
        private Random random = new();

        public OsuAIInputHandler(SharedActionReader memory, Bindable<long> inputCollectID)
        {
            Logger.Log("Input Handler Created");
            this.memory = memory;
            this.inputCollectID.BindTo(inputCollectID);
        }

        public override bool IsActive => true;
        public override double? SetFrameFromTime(double time) => time;
        public sealed override void CollectPendingInputs(List<IInput> inputs)
        {
            base.CollectPendingInputs(inputs);
            CollectAIInputs(inputs);
            Logger.Log("Test");
        }

        private bool put = false;

        protected void CollectAIInputs(List<IInput> inputs)
        {
            if (!memory.TryRead(out var action)) return;

            inputCollectID.Value++;

            inputs.Add(new MousePositionAbsoluteInput
            {
                Position = GamefieldToScreenSpace(new osuTK.Vector2(random.NextSingle() * 512, random.NextSingle() * 384))
            });

            if (put)
                inputs.Add(new ReplayState<OsuAction>
                {
                    PressedActions = [OsuAction.LeftButton]
                });

            put = !put;
        }
    }
}
