// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.
#pragma warning disable IDE1006 // Naming Styles

using System;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Threading;

namespace osu.Game.Rulesets.Osu.AI
{
    public unsafe class TripleBuffer : IDisposable
    {

        private const int FREE = 0;
        private const int WRITING = 1;
        private const int READY = 2;
        private const int READING = 3;

        private const int SLOT_COUNT = 3;
        private const int HEADER_SIZE = 16; // 4 bytes for each slot state

        private readonly int payloadSize;
        private readonly int slotSize;
        private readonly long totalSize;

        private byte[] buffer;

        private byte* basePtr;

        private MemoryMappedFile mmf;
        private MemoryMappedViewAccessor accessor;

        public TripleBuffer(string name, int payloadSize)
        {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                throw new PlatformNotSupportedException();

            this.payloadSize = payloadSize;
            slotSize = (HEADER_SIZE + payloadSize + 7) & ~7; // Align to 8 bytes
            totalSize = (long)slotSize * SLOT_COUNT;

            buffer = new byte[totalSize];

            // Declare a memory space to write
            mmf = MemoryMappedFile.CreateOrOpen(name, totalSize);
            accessor = mmf.CreateViewAccessor(0, totalSize, MemoryMappedFileAccess.ReadWrite);

            accessor.SafeMemoryMappedViewHandle.AcquirePointer(ref basePtr);
            basePtr += accessor.PointerOffset;
        }

        private byte* getSlotPtr(int slotIndex)
        {
            return basePtr + slotIndex * slotSize;
        }

        private int atomicRead(int* state)
        {
            return Volatile.Read(ref *state);
        }

        // ------------
        // Producer
        // ------------
        public bool TryPublish(
            ref byte[] payload,
            long frameID)
        {
            if (payload.Length != payloadSize)
                throw new ArgumentException("Invalid payload size");

            int slotIndex = -1;
            byte* slot = null;

            // Acquire FREE slot
            for (int i = 0; i < SLOT_COUNT; i++)
            {
                byte* p = getSlotPtr(i);

                int old = Interlocked.CompareExchange(
                    ref *(int*)p,
                    WRITING,
                    FREE
                );

                if (old == FREE)
                {
                    slotIndex = i;
                    slot = p;
                    break;
                }
            }

            // No available slot
            if (slotIndex == -1)
                return false;

            try
            {
                *(long*)(slot + 8) = frameID;

                fixed (byte* src = payload)
                {
                    Buffer.MemoryCopy(
                        src,
                        slot + HEADER_SIZE,
                        payloadSize,
                        payloadSize
                    );
                }

                // Publish only after all data is written
                Interlocked.Exchange(
                    ref *(int*)slot,
                    READY
                );

                return true;
            }
            catch
            {
                Interlocked.Exchange(
                    ref *(int*)slot,
                    FREE
                );

                throw;
            }
        }
        // ---------------------------
        // Consumer
        // ---------------------------

        public bool TryReadLatest(
            out long frameID,
            out ReadOnlySpan<byte> span)
        {
            frameID = -1;
            span = MemoryMarshal.CreateReadOnlySpan(ref buffer[0], payloadSize);

            int latestIndex = -1;
            long latestFrame = long.MinValue;

            // Find newest READY slot
            for (int i = 0; i < SLOT_COUNT; i++)
            {
                byte* p = getSlotPtr(i);

                if (atomicRead((int*)p) != READY)
                    continue;

                long id = *(long*)(p + 8);

                if (id > latestFrame)
                {
                    latestFrame = id;
                    latestIndex = i;
                }
            }

            if (latestIndex == -1)
                return false;

            byte* selected = getSlotPtr(latestIndex);

            // Acquire reading ownership
            int old = Interlocked.CompareExchange(
                ref *(int*)selected,
                READING,
                READY
            );

            if (old != READY)
                return false;

            try
            {
                frameID = *(long*)(selected + 8);

                fixed (byte* dst = span)
                {
                    Buffer.MemoryCopy(
                        selected + HEADER_SIZE,
                        dst,
                        payloadSize,
                        payloadSize
                    );
                }
            }
            finally
            {
                Interlocked.Exchange(
                    ref *(int*)selected,
                    FREE
                );
            }

            // Discard older pending frames
            for (int i = 0; i < SLOT_COUNT; i++)
            {
                if (i == latestIndex)
                    continue;

                byte* p = getSlotPtr(i);

                if (atomicRead((int*)p) != READY)
                    continue;

                long id = *(long*)(p + 8);

                if (id <= frameID)
                {
                    Interlocked.CompareExchange(
                        ref *(int*)p,
                        FREE,
                        READY
                    );
                }
            }

            return true;
        }
        public void Dispose()
        {
            accessor?.SafeMemoryMappedViewHandle.ReleasePointer();
            accessor?.Dispose();
            mmf?.Dispose();
        }
    }
}

