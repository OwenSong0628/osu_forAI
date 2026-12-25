// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Input;
using osu.Game.Beatmaps;
using osu.Game.Input.Handlers;
using osu.Game.Replays;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Osu.Configuration;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Replays;
using osu.Game.Rulesets.UI;
using osu.Game.Rulesets.Osu.Objects.Drawables;
using osu.Game.Rulesets.Objects;
using osu.Game.Scoring;
using osu.Game.Screens.Play;
using osuTK;
using osu.Game.Rulesets.Osu.AI;
using osu.Game.Rulesets.Osu.AI.Play;
using osu.Game.AI;
using osu.Framework.Logging;


namespace osu.Game.Rulesets.Osu.UI
{
    public partial class DrawableOsuRuleset : DrawableRuleset<OsuHitObject>
    {
        private Bindable<bool>? cursorHideEnabled;

        public new OsuInputManager KeyBindingInputManager => (OsuInputManager)base.KeyBindingInputManager;

        public new OsuPlayfield Playfield => (OsuPlayfield)base.Playfield;

        private OsuPlayfield.AIPlayfield aIPlayfield = null!;

        private ObjectTracker objectTracker = null!;
        private RewardTracker rewardTracker = null!;
        private SharedActionReader? actionReader = null;
        private ObservationWriter? observationWriter = null;
        private SharedStatusHandler? statusHandler = null!;

        private Bindable<long> frameIDBindable = new();
        private Bindable<long> inputCollectID = new(1);
        private Bindable<int> episodeID = new();
        private long objectID = 1;

        public event Action<DrawableHitObject>? OnNewAliveObject;


        /// <summary>
        /// All the HitObject should be processed is collected here
        /// The key is the reference of the HitObject
        /// </summary>
        public readonly Dictionary<HitObject, long> ObjectIdDict = new(ReferenceEqualityComparer.Instance);

        protected new OsuRulesetConfigManager Config => (OsuRulesetConfigManager)base.Config;

        public DrawableOsuRuleset(Ruleset ruleset, IBeatmap beatmap, IReadOnlyList<Mod>? mods = null)
            : base(ruleset, beatmap, mods)
        {
        }

        /*
        Loading order
        0. DrawableRuleset
        1. Input Manager
        2. Load()
        3. Replay Recorder
        */

        [BackgroundDependencyLoader]
        private void load(ReplayPlayer? replayPlayer)
        {
            frameIDBindable.Value = 0;
            actionReader = new();
            rewardTracker = new RewardTracker(ObjectIdDict, frameIDBindable);
            OnNewAliveObject += rewardTracker.CollectObjects;


            if (replayPlayer != null)
            {
                ReplayAnalysisOverlay analysisOverlay;
                PlayfieldAdjustmentContainer.Add(analysisOverlay = new ReplayAnalysisOverlay(replayPlayer.Score.Replay));
                Overlays.Add(analysisOverlay.CreateProxy().With(p => p.Depth = float.NegativeInfinity));
                replayPlayer.AddSettings(new ReplayAnalysisSettings(Config));

                cursorHideEnabled = Config.GetBindable<bool>(OsuRulesetSetting.ReplayCursorHideEnabled);

                // I have little faith in this working (other things touch cursor visibility) but haven't broken it yet.
                // Let's wait for someone to report an issue before spending too much time on it.
                cursorHideEnabled.BindValueChanged(enabled => Playfield.Cursor.FadeTo(enabled.NewValue ? 0 : 1), true);
            }
        }


        public override DrawableHitObject<OsuHitObject>? CreateDrawableRepresentation(OsuHitObject h) => null;

        public override bool ReceivePositionalInputAt(Vector2 screenSpacePos) => true; // always show the gameplay cursor

        protected override Playfield CreatePlayfield()
        {
            aIPlayfield = new OsuPlayfield.AIPlayfield();
            return aIPlayfield;
        }

        protected override PassThroughInputManager CreateInputManager() => new OsuInputManager(Ruleset.RulesetInfo, frameIDBindable);


        public override PlayfieldAdjustmentContainer CreatePlayfieldAdjustmentContainer() => new OsuPlayfieldAdjustmentContainer { AlignWithStoryboard = true };

        protected override ResumeOverlay CreateResumeOverlay()
        {
            if (Mods.Any(m => m is OsuModAutopilot or OsuModTouchDevice))
                return new DelayedResumeOverlay { Scale = new Vector2(0.65f) };

            return new OsuResumeOverlay();
        }

        private void collectObjects()
        {
            foreach (var obj in aIPlayfield.AliveObjects)
            {
                if (ObjectIdDict.TryAdd(obj.HitObject, objectID))
                {
                    if (obj is DrawableSlider slider)
                    {
                        foreach (var nested in slider.NestedHitObjects)
                        {
                            if (ObjectIdDict.TryAdd(nested.HitObject, objectID))
                            {
                                OnNewAliveObject?.Invoke(nested);
                            }
                        }
                    }
                    else if (obj is DrawableHitCircle)
                    {
                        OnNewAliveObject?.Invoke(obj);
                    }
                    else if (obj is DrawableSpinner spinner)
                    {
                        foreach (var nested in spinner.NestedHitObjects)
                        {
                            if (ObjectIdDict.TryAdd(nested.HitObject, objectID))
                            {
                                OnNewAliveObject?.Invoke(nested);
                            }
                        }
                    }

                    objectID++;
                }
            }
        }

        protected override void UpdateAfterChildren()
        {
            base.UpdateAfterChildren();
            collectObjects();

            byte state = objectTracker!.Update(out _);
            observationWriter!.Write(state);
            statusHandler!.Update(state);


            frameIDBindable.Value++;

        }

        protected override ReplayInputHandler CreateReplayInputHandler(Replay replay) => new OsuFramedReplayInputHandler(replay);



        // Activating only when AIPlayer is activated
        protected override AIInputHandler CreateAIInputHandler(PlayingStateContainer playingStateContainer)
        {
            objectTracker = new ObjectTracker(aIPlayfield, playingStateContainer, ObjectIdDict);
            statusHandler = new SharedStatusHandler(new RestartHandler(playingStateContainer), episodeID);
            observationWriter = new ObservationWriter(objectTracker, rewardTracker, frameIDBindable, episodeID);
            return new OsuAIInputHandler(actionReader!, inputCollectID);
        }

        protected override ReplayRecorder CreateReplayRecorder(Score score) => new OsuReplayRecorder(score);


        public override double GameplayStartTime
        {
            get
            {
                if (Objects.FirstOrDefault() is OsuHitObject first)
                    return first.StartTime - Math.Max(2000, first.TimePreempt);

                return 0;
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            observationWriter?.Dispose();
            statusHandler?.Dispose();
            Logger.Log("DrawableRuleset Disposed!");
            base.Dispose(isDisposing);
        }
    }
}
