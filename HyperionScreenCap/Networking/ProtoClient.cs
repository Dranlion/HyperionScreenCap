using System;

namespace HyperionScreenCap.Networking
{
    /// <summary>
    /// Client for the protobuf server of Hyperion (port 19445 by default).
    /// The few messages used are encoded directly: no library, no copy of the image.
    /// </summary>
    /// <remarks>
    /// Wire format, from Hyperion's message.proto:
    /// HyperionRequest { required Command command = 1; extensions: ImageRequest = 11, ClearRequest = 12 }
    /// ImageRequest { priority = 1; imagewidth = 2; imageheight = 3; bytes imagedata = 4; duration = 5 }
    /// ClearRequest { priority = 1 }
    /// Each message is preceded by its size on 4 bytes, big endian.
    /// </remarks>
    class ProtoClient : HyperionClient
    {
        private const int COMMAND_IMAGE = 2;
        private const int COMMAND_CLEAR = 3;

        private byte[] _buffer = new byte[256];

        public ProtoClient(string host, int port, int priority, int messageDuration) : base(host, port, priority, messageDuration)
        {
        }

        protected override void SendImageDataMessage(byte[] pixeldata, int width, int height)
        {
            int dataLength = Math.Min(pixeldata.Length, width * height * 3);
            int imageRequestSize = FieldSize(1, _priority) + FieldSize(2, width) + FieldSize(3, height)
                + 1 + VarintSize((uint) dataLength) + dataLength
                + FieldSize(5, _messageDuration);
            int requestSize = FieldSize(1, COMMAND_IMAGE) + 1 + VarintSize((uint) imageRequestSize) + imageRequestSize;

            EnsureCapacity(4 + requestSize);
            int position = WriteHeader(requestSize);
            position = WriteField(position, 1, COMMAND_IMAGE);
            position = WriteLengthDelimited(position, 11, imageRequestSize);
            position = WriteField(position, 1, _priority);
            position = WriteField(position, 2, width);
            position = WriteField(position, 3, height);
            position = WriteLengthDelimited(position, 4, dataLength);
            Buffer.BlockCopy(pixeldata, 0, _buffer, position, dataLength);
            position += dataLength;
            position = WriteField(position, 5, _messageDuration);

            WriteMessage(_buffer, position);
        }

        protected override void SendClearPriorityMessage()
        {
            int clearRequestSize = FieldSize(1, _priority);
            int requestSize = FieldSize(1, COMMAND_CLEAR) + 1 + VarintSize((uint) clearRequestSize) + clearRequestSize;

            EnsureCapacity(4 + requestSize);
            int position = WriteHeader(requestSize);
            position = WriteField(position, 1, COMMAND_CLEAR);
            position = WriteLengthDelimited(position, 12, clearRequestSize);
            position = WriteField(position, 1, _priority);

            WriteMessage(_buffer, position);
        }

        #region Protobuf encoding

        private void EnsureCapacity(int size)
        {
            if ( _buffer.Length < size )
                _buffer = new byte[Math.Max(size, _buffer.Length * 2)];
        }

        private int WriteHeader(int size)
        {
            _buffer[0] = (byte) (size >> 24);
            _buffer[1] = (byte) (size >> 16);
            _buffer[2] = (byte) (size >> 8);
            _buffer[3] = (byte) size;
            return 4;
        }

        /// <summary>
        /// int32 field: negative values are sign extended to 64 bits, as protobuf does.
        /// </summary>
        private static ulong Int32ToVarint(int value)
        {
            return (ulong) (long) value;
        }

        internal static int VarintSize(ulong value)
        {
            int size = 1;
            while ( value >= 0x80 )
            {
                value >>= 7;
                size++;
            }
            return size;
        }

        private static int FieldSize(int fieldNumber, int value)
        {
            return VarintSize((ulong) (fieldNumber << 3)) + VarintSize(Int32ToVarint(value));
        }

        private int WriteVarint(int position, ulong value)
        {
            while ( value >= 0x80 )
            {
                _buffer[position++] = (byte) (value | 0x80);
                value >>= 7;
            }
            _buffer[position++] = (byte) value;
            return position;
        }

        private int WriteField(int position, int fieldNumber, int value)
        {
            position = WriteVarint(position, (ulong) (fieldNumber << 3));
            return WriteVarint(position, Int32ToVarint(value));
        }

        private int WriteLengthDelimited(int position, int fieldNumber, int length)
        {
            position = WriteVarint(position, (ulong) ((fieldNumber << 3) | 2));
            return WriteVarint(position, (ulong) length);
        }

        #endregion

        public override string ToString()
        {
            return $"Protobuf {_host}:{_port} (priority {_priority})";
        }
    }
}
