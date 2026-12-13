// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Runtime.InteropServices;
using osu.Framework.Bindables;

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

        public ObservationWriter(ObjectTracker objectTracker, RewardTracker rewardTracker, Bindable<long> frameIDBindable, string name = "osu_obs")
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
        }
        private byte[] structToBytes<T>(ref T str) where T : unmanaged
        {
            ReadOnlySpan<byte> span = MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref str, 1));
            return span.ToArray();
        }

        public void Write()
        {
            MemoryMarshal.AsBytes(objectTracker.GetObservation).CopyTo(payload);

            MemoryMarshal.AsBytes(objectTracker.ObjectData).CopyTo(payload.AsSpan()[objectDataOffset..]);

            MemoryMarshal.AsBytes(rewardTracker.Rewards.AsSpan()).CopyTo(payload.AsSpan()[rewardDataOffset..]);

            tripleBuffer.TryPublish(ref payload, frameIDBindable.Value);
        }


        public void Dispose()
        {
            // Send a end frame0
            ObjectTracker.FrameObservation doneFrame = new();
            Array.Copy(structToBytes(ref doneFrame), payload, sizeOfObservation);
            tripleBuffer.TryPublish(ref payload, 0L);
        }
    }
}
