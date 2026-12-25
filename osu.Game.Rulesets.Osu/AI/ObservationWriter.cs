// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Runtime.InteropServices;
using osu.Framework.Bindables;
using osu.Framework.Logging;

namespace osu.Game.Rulesets.Osu.AI
{
    public class ObservationWriter : IDisposable
    {
        private ObjectTracker objectTracker;
        private RewardTracker rewardTracker;
        private int sizeOfObservation = Marshal.SizeOf<ObjectTracker.FrameObservation>();
        private int sizeofOsuObjectData = Marshal.SizeOf<ObjectTracker.OsuObjectsData>();
        private int sizeOfReward = Marshal.SizeOf<RewardTracker.RewardEvent>();
        private Bindable<long> frameIDBindable;
        private int totalSize;
        private int bufferSizeOfSharedObservation;
        private int bufferSizeOfObjectData;
        private int bufferSizeOfReward;
        private int objectDataOffset => bufferSizeOfSharedObservation;
        private int rewardDataOffset => bufferSizeOfSharedObservation + bufferSizeOfObjectData;
        private byte[] payload;

        private TripleBuffer tripleBuffer;

        private Bindable<int> episodeID = new();

        public ObservationWriter(ObjectTracker objectTracker, RewardTracker rewardTracker, Bindable<long> frameIDBindable, Bindable<int> episodeID, string name = "osu_obs")
        {
            this.objectTracker = objectTracker;
            this.rewardTracker = rewardTracker;
            this.frameIDBindable = frameIDBindable;

            bufferSizeOfSharedObservation = sizeOfObservation;
            bufferSizeOfObjectData = sizeofOsuObjectData * 10;
            bufferSizeOfReward = sizeOfReward * 10;

            totalSize =
                bufferSizeOfObjectData
                + bufferSizeOfReward
                + bufferSizeOfSharedObservation;


            payload = new byte[totalSize];

            tripleBuffer = new TripleBuffer(name, totalSize);
            episodeID.BindTo(this.episodeID);
        }
        private byte[] structToBytes<T>(ref T str) where T : unmanaged
        {
            ReadOnlySpan<byte> span = MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref str, 1));
            return span.ToArray();
        }

        public void Write(byte state)
        {
            MemoryMarshal.AsBytes(objectTracker.GetObservation).CopyTo(payload);

            MemoryMarshal.AsBytes(objectTracker.ObjectData).CopyTo(payload.AsSpan()[objectDataOffset..]);

            MemoryMarshal.AsBytes(rewardTracker.Rewards.AsSpan()).CopyTo(payload.AsSpan()[rewardDataOffset..]);

            if (!tripleBuffer.TryPublish(ref payload, frameIDBindable.Value) && state == 2)
            {
                Logger.Log($"Fails to Publish Frame: {frameIDBindable.Value}, is alive: {state == 2}");
            }
        }


        public void Dispose()
        {
            // Send a end frame0
            ObjectTracker.FrameObservation doneFrame = new();
            Array.Copy(structToBytes(ref doneFrame), payload, sizeOfObservation);
            tripleBuffer.TryPublish(ref payload, 0L);
            GC.SuppressFinalize(this);
        }
    }
}
