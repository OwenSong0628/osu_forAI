// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Osu.Objects.Drawables;
using osu.Game.Rulesets.Judgements;
using System.Collections.Generic;
using System;
using osu.Game.Rulesets.Scoring;
using System.Runtime.InteropServices;
using osu.Game.Rulesets.Objects;
using osu.Framework.Bindables;

namespace osu.Game.Rulesets.Osu.AI
{
    public class RewardTracker
    {
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct RewardEvent
        {
            public long FrameID;
            public long EventID;
            public long ObjectId;
            public int ObjectType;
            public int ResultType;
            public double TimeOffset;
            // If failed due to this judgement, the failed field will be set to 1
            public byte Failed;
            public RewardEvent()
            {
                EventID = -1;
                ObjectId = 0;
                ObjectType = 0;
                ResultType = 0;
                TimeOffset = -1;
                Failed = 0;
            }
        }
        private readonly Dictionary<Type, int> objectType = new()
        {
            // HitCircle
            [typeof(DrawableHitCircle)] = 1,

            // Slider
            [typeof(DrawableSliderHead)] = 2,
            [typeof(DrawableSliderTail)] = 3,
            [typeof(DrawableSlider)] = 4,
            [typeof(DrawableSliderRepeat)] = 5,
            [typeof(DrawableSliderTick)] = 6,

            // Spinner
            [typeof(DrawableSpinner)] = 7,
            [typeof(DrawableSpinnerTick)] = 8,
            [typeof(DrawableSpinnerBonusTick)] = 9,
        };

        /// <summary>
        /// Convert hit result to number, the actual score is adjusted by Python
        /// </summary>
        private readonly Dictionary<HitResult, int> scoreConverter = new()
        {
            // HitCircle, Spinner, SliderHead
            {HitResult.Great, 1},
            {HitResult.Good, 2},
            {HitResult.Ok, 3},
            {HitResult.Meh, 4},
            {HitResult.Miss, 5},

            // SliderTick, SliderRepeat
            {HitResult.LargeTickHit, 6},
            {HitResult.LargeTickMiss, 7},

            // SpinnerTick
            {HitResult.SmallBonus, 8},
            // SpinnerBonusTick
            {HitResult.LargeBonus, 9},

            // Slider
            {HitResult.SliderTailHit, 10},
            {HitResult.IgnoreHit, 0},
            {HitResult.IgnoreMiss, 0},
        };

        private Bindable<long> frameIDBindable = new();
        private long eventID;
        // RingBuffer to store the last 10 reward events
        public RingBuffer<RewardEvent> Rewards = new RingBuffer<RewardEvent>(10);
        private Dictionary<HitObject, long> objectIdDict;
        public RewardTracker(Dictionary<HitObject, long> objectIdDict, Bindable<long> frameIDBindable)
        {
            this.frameIDBindable = frameIDBindable.GetBoundCopy();
            this.objectIdDict = objectIdDict;

            eventID = 1;
        }

        public void CollectObjects(DrawableHitObject obj)
        {
            obj.OnNewResult += ScoreGetter;
        }
        public void ScoreGetter(DrawableHitObject obj, JudgementResult result)
        {
            // Prevent from duplicated triggering of this function
            obj.OnNewResult -= ScoreGetter;

            Rewards.Add(new RewardEvent
            {
                ObjectType = objectType[obj.GetType()],
                ObjectId = objectIdDict[obj.HitObject],
                ResultType = scoreConverter[result.Type],
                TimeOffset = result.TimeOffset / 1000f,
                EventID = eventID,
                FrameID = frameIDBindable.Value,
                Failed = (byte)(result.FailedAtJudgement ? 1 : 0),
            });

            eventID++;
        }


        public class RingBuffer<T> where T : struct
        {
            private readonly T[] buffer;
            private int head;
            private int index;
            private int count;
            private int capacity;

            public RingBuffer(int capacity)
            {
                this.capacity = capacity;
                buffer = new T[capacity * 2];
                head = 0;
                index = 0;
                count = 0;
            }

            public void Add(T item)
            {
                buffer[index] = item;
                buffer[index + capacity] = item; // Duplicate the item for easier retrieval

                index = (index + 1) % capacity;

                if (count == capacity)
                {
                    head = (head + 1) % capacity; // Overwrite the oldest item
                }
                else
                {
                    count++;
                }
            }

            public ReadOnlySpan<T> AsSpan() => MemoryMarshal.CreateReadOnlySpan(ref buffer[head], capacity);

        }
    }
}
