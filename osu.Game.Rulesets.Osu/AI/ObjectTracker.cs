// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu.UI;
using osu.Game.Rulesets.Osu.Objects.Drawables;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.AI;
using osu.Game.Rulesets.Objects;
using osuTK;


namespace osu.Game.Rulesets.Osu.AI
{
    public class ObjectTracker
    {
        /// <summary>
        /// Frame observation
        /// </summary>
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct FrameObservation
        {
            public byte PlayingState;
            public double CurrentTime;
            public CursorRuntimeData Cursor;
            public SliderRuntimeData Slider;
            public SpinnerRuntimeData Spinner;
            public FrameObservation() // Prevent from uninitialised when being written in memory or file
            {
                PlayingState = 0;
                CurrentTime = 0;
                Cursor = new();
                Slider = new();
                Spinner = new();
            }
        }

        /// <summary>
        /// HitCircle and SliderHead
        /// All the variables is normalised
        /// </summary>
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct OsuObjectsData
        {
            public long ObjectId;
            // One hot encoding
            public byte IsCircle;
            public byte IsSlider;
            public byte IsSpinner;
            public float X;
            public float Y;
            public float DistanceToCursorX;
            public float DistanceToCursorY;
            public float ScalarDistance;
            public double TimeToHit;
            public OsuObjectsData()
            {
                ObjectId = 0;
                IsCircle = 0;
                IsSlider = 0;
                IsSpinner = 0;
                X = 0;
                Y = 0;
                DistanceToCursorX = 0;
                DistanceToCursorY = 0;
                ScalarDistance = -1;
                TimeToHit = -1;
            }
        }

        /// <summary>
        /// SliderBall only
        /// All the variables is normalised
        /// </summary>
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct SliderRuntimeData
        {
            public long SliderId;
            public float X;
            public float Y;
            public float DistanceToCursorX;
            public float DistanceToCursorY;
            public float ScalarDistance;
            public double Velocity;
            public double Progress;
            public float DirectionX;
            public float DirectionY;
            public SliderRuntimeData()
            {
                SliderId = 0;
                X = 0;
                Y = 0;
                DistanceToCursorX = 0;
                DistanceToCursorY = 0;
                ScalarDistance = -1;
                Velocity = 0;
                Progress = -1;
                DirectionX = 0;
                DirectionY = 0;
            }
        }
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct SpinnerRuntimeData
        {
            public double SpinsPerMinute;
            public double RequiredSPM;
            public double Progress;
            public double RemainingTime;
            public SpinnerRuntimeData()
            {
                SpinsPerMinute = 0;
                RequiredSPM = 0;
                Progress = -1;
                RemainingTime = -1;
            }
        }
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct CursorRuntimeData
        {
            public float X;
            public float Y;
            public double VelocityX;
            public double VelocityY;
            public CursorRuntimeData()
            {
                X = 0;
                Y = 0;
                VelocityX = 0;
                VelocityY = 0;
            }
        }
        private Dictionary<Type, int> objectType = new()
        {
            [typeof(DrawableHitCircle)] = 1,

            [typeof(DrawableSliderHead)] = 2,
            [typeof(DrawableSliderTail)] = 3,
            [typeof(DrawableSlider)] = 4,
            [typeof(DrawableSliderRepeat)] = 5,
            [typeof(DrawableSliderTick)] = 6,

            [typeof(DrawableSpinner)] = 7,
            [typeof(DrawableSpinnerTick)] = 8,
            [typeof(DrawableSpinnerBonusTick)] = 9,
        };

        private readonly OsuPlayfield.AIPlayfield? playfield;
        private FrameObservation observation;

        private OsuObjectsData[] dataArray;
        public ReadOnlySpan<OsuObjectsData> ObjectData => MemoryMarshal.CreateReadOnlySpan(ref dataArray[0], dataArray.Length);
        public ReadOnlySpan<FrameObservation> GetObservation => MemoryMarshal.CreateReadOnlySpan(ref observation, 1);
        private int count;
        private double previousTime;
        private bool hasPreviousCursor;
        private float previousCursorX;
        private float previousCursorY;
        private DrawableSlider? firstSlider = null;
        private long? sliderId = null;
        private DrawableSpinner? firstSpinner = null;
        private PlayingStateContainer playingStateContainer;
        private Dictionary<HitObject, long> objectIdDict;

        public ObjectTracker(OsuPlayfield.AIPlayfield playfield, PlayingStateContainer playingStateContainer, Dictionary<HitObject, long> objectIdDict)
        {
            this.playfield = playfield;
            this.playingStateContainer = playingStateContainer;
            this.objectIdDict = objectIdDict;
            // The first frame
            previousCursorX = (playfield.CursorPosition.X - 256f) / 256f;
            previousCursorY = (playfield.CursorPosition.Y - 192f) / 192f;
            dataArray = new OsuObjectsData[10];
            previousTime = 0;
            hasPreviousCursor = false;
        }
        public byte Update(out Vector2 cursor)
        {
            observation = new(); // Reset the observation
            IEnumerable<DrawableHitObject>? nextObjects = playfield?.HitObjectContainer.Get10AliveObjects();
            trackCursor(); // Objects need the coordinate of the cursor to calculate the relative position
            getNext10Objects(nextObjects); // Here a new frame observation is created
            trackSliderBall();
            trackSpinner();
            cursor = new Vector2
            { X = observation.Cursor.X, Y = observation.Cursor.Y };
            return trackGameState();
        }
        private void trackCursor()
        {
            observation.CurrentTime = playfield!.CurrentTime;
            double dt = (observation.CurrentTime - previousTime) / 100f;

            // Normalise cursor position
            observation.Cursor.X = Math.Clamp((playfield!.CursorPosition.X - 256f) / 256f, -1f, 1f);
            observation.Cursor.Y = Math.Clamp((playfield!.CursorPosition.Y - 192f) / 192f, -1f, 1f);
            if (dt <= 0 || !hasPreviousCursor)
            {
                observation.Cursor.VelocityX = 0d;
                observation.Cursor.VelocityY = 0d;
                hasPreviousCursor = true;
            }
            else
            {
                float dx = observation.Cursor.X - previousCursorX;
                float dy = observation.Cursor.Y - previousCursorY;

                observation.Cursor.VelocityX = Math.Clamp(dx / dt, -10f, 10f);
                observation.Cursor.VelocityY = Math.Clamp(dy / dt, -10f, 10f);
            }

            previousTime = observation.CurrentTime;
            previousCursorX = observation.Cursor.X;
            previousCursorY = observation.Cursor.Y;
        }
        private void getNext10Objects(IEnumerable<DrawableHitObject>? nextObjects)
        {
            firstSlider = null;
            sliderId = null;
            firstSpinner = null;

            if (nextObjects is null) return;

            count = 0;

            observation.CurrentTime = playfield!.CurrentTime;


            bool findFirstSlider = false;
            bool findFirstSpinner = false;

            dataArray = new OsuObjectsData[10];

            foreach (DrawableHitObject obj in nextObjects)
            {
                // All the data is normalised
                var data = new OsuObjectsData();

                if (!objectIdDict.TryGetValue(obj.HitObject, out long id))
                    throw new InvalidOperationException("All of the existing object should be recorded");

                data.ObjectId = id;


                int objTypeInt = objectType[obj.GetType()];


                switch (objTypeInt)
                {
                    case 1: // HitCircle
                    {
                        data.IsCircle = 1;
                        // Make sure that the position is absolute position
                        Vector2 position = ((OsuHitObject)obj.HitObject).StackedPosition;

                        // Relative Position
                        data.X = (position.X - 256f) / 256f;
                        data.Y = (position.Y - 192f) / 192f;
                        data.DistanceToCursorX = data.X - observation.Cursor.X;
                        data.DistanceToCursorY = data.Y - observation.Cursor.Y;
                        data.ScalarDistance = (float)Math.Sqrt(data.DistanceToCursorX * data.DistanceToCursorX + data.DistanceToCursorY * data.DistanceToCursorY);

                        double TimeToHit = obj.HitObject.StartTime - observation.CurrentTime;
                        data.TimeToHit = TimeToHit / 1000f;
                    }
                    break;
                    case 4: // Slider
                    {
                        data.IsSlider = 1;
                        Vector2 position = ((DrawableSlider)obj).HitObject.StackedPosition;

                        // Relative Position
                        data.X = (position.X - 256f) / 256f;
                        data.Y = (position.Y - 192f) / 192f;
                        data.DistanceToCursorX = data.X - observation.Cursor.X;
                        data.DistanceToCursorY = data.Y - observation.Cursor.Y;
                        data.ScalarDistance = (float)Math.Sqrt(data.DistanceToCursorX * data.DistanceToCursorX + data.DistanceToCursorY * data.DistanceToCursorY);

                        double TimeToHit = obj.HitObject.StartTime - observation.CurrentTime;
                        data.TimeToHit = TimeToHit / 1000f;

                        if (!findFirstSlider)
                        {
                            findFirstSlider = true;
                            sliderId = data.ObjectId;
                            // Only when the time to hit of the slider is less than 10ms, the slider ball appears in the frame.
                            if (TimeToHit <= 10)
                                firstSlider = (DrawableSlider)obj;
                        }
                    }
                    break;
                    case 7: // Spinner
                    {
                        data.IsSpinner = 1;
                        // It is no need to calculate the position of a spinner
                        double TimeToHit = obj.HitObject.StartTime - playfield!.CurrentTime;
                        data.TimeToHit = TimeToHit / 1000f;

                        if (!findFirstSpinner)
                        {
                            findFirstSpinner = true;
                            firstSpinner = (DrawableSpinner)obj;
                        }
                    }
                    break;
                }

                dataArray[count] = data;

                count++;
            }
        }
        private void trackSliderBall()
        {
            if (firstSlider is null) return;

            observation.Slider.SliderId = (long)sliderId!;

            // Time
            double remainingTime = firstSlider.HitObject.EndTime - playfield!.CurrentTime;
            double totalTime = firstSlider.HitObject.Duration;
            double progress = Math.Clamp(1f - (remainingTime / totalTime), 0f, 1f);

            // Position
            var position = firstSlider.Ball.Position + firstSlider.HitObject.StackedPosition;

            double velocity = firstSlider.HitObject.Velocity;
            observation.Slider.Velocity = velocity / 10f;

            // Progress
            observation.Slider.Progress = progress;

            observation.Slider.X = Math.Clamp((position.X - 256f) / 256f, -1f, 1f);
            observation.Slider.Y = Math.Clamp((position.Y - 192f) / 192f, -1f, 1f);

            // Distance to cursor
            // Both variable are normalised
            observation.Slider.DistanceToCursorX = observation.Slider.X - observation.Cursor.X;
            observation.Slider.DistanceToCursorY = observation.Slider.Y - observation.Cursor.Y;
            observation.Slider.ScalarDistance =
                (float)Math.Sqrt(
                      observation.Slider.DistanceToCursorX * observation.Slider.DistanceToCursorX
                    + observation.Slider.DistanceToCursorY * observation.Slider.DistanceToCursorY);

            var nextPosition = firstSlider.HitObject.StackedPosition + firstSlider.HitObject.CurvePositionAt(Math.Clamp(progress + 0.1f, 0, 1));
            var deltaPosition = nextPosition - position;
            observation.Slider.DirectionX = deltaPosition.X / 256f;
            observation.Slider.DirectionY = deltaPosition.Y / 192f;

        }
        private void trackSpinner()
        {
            if (firstSpinner is null) return;

            // Time
            double remainingTime = firstSpinner.HitObject.EndTime - playfield!.CurrentTime;
            double totalTime = firstSpinner.HitObject.Duration; // ms
            observation.Spinner.Progress = Math.Clamp(1f - (remainingTime / totalTime), 0f, 1f);
            observation.Spinner.RemainingTime = remainingTime / 1000f;

            // The spm calculated by osu for each frame
            observation.Spinner.SpinsPerMinute = firstSpinner.SpinsPerMinute.Value / 60 / 10; // SPM / 600
            observation.Spinner.RequiredSPM = firstSpinner.HitObject.SpinsRequiredForBonus / totalTime * 100; // SPM / 600

        }
        private byte trackGameState()
        {
            observation.PlayingState = (byte)playingStateContainer.LocalUserPlayingState;
            return observation.PlayingState; // 0: NotPlaying, 1: Break, 2: Playing
        }
    }
}
