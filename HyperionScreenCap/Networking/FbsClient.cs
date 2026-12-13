using Google.FlatBuffers;
using hyperionnet;
using System;

namespace HyperionScreenCap.Networking
{
    /// <summary>
    /// Client for the FlatBuffers server of Hyperion.ng (port 19400 by default).
    /// </summary>
    class FbsClient : HyperionClient
    {
        private const string ORIGIN = "HyperionScreenCap";

        private readonly FlatBufferBuilder _builder = new FlatBufferBuilder(1024);
        private byte[] _sendBuffer = new byte[1024];
        private bool _prioritySet;

        public FbsClient(string host, int port, int priority, int messageDuration) : base(host, port, priority, messageDuration)
        {
        }

        protected override void OnConnected()
        {
            // The priority registration is per connection: it must be sent again after a reconnection
            _prioritySet = false;
        }

        protected override void SendImageDataMessage(byte[] pixeldata, int width, int height)
        {
            if ( !_prioritySet )
            {
                // Sent twice, like previous versions, in case the first one is dropped
                SendPriorityRegistrationMessage();
                SendPriorityRegistrationMessage();
                _prioritySet = true;
            }
            int dataLength = Math.Min(pixeldata.Length, width * height * 3);

            _builder.Clear();
            _builder.StartVector(1, dataLength, 1);
            _builder.Add(new ArraySegment<byte>(pixeldata, 0, dataLength));
            VectorOffset rawImageDataOffset = _builder.EndVector();
            var rawImageOffset = RawImage.CreateRawImage(_builder, rawImageDataOffset, width, height);
            var imageOffset = Image.CreateImage(_builder, ImageType.RawImage, rawImageOffset.Value, _messageDuration);
            var requestOffset = Request.CreateRequest(_builder, Command.Image, imageOffset.Value);
            _builder.Finish(requestOffset.Value);
            SendFinishedMessage();
        }

        protected override void SendClearPriorityMessage()
        {
            _builder.Clear();
            var clearOffset = Clear.CreateClear(_builder, _priority);
            var requestOffset = Request.CreateRequest(_builder, Command.Clear, clearOffset.Value);
            _builder.Finish(requestOffset.Value);
            SendFinishedMessage();
        }

        private void SendPriorityRegistrationMessage()
        {
            _builder.Clear();
            var originOffset = _builder.CreateString(ORIGIN);
            var registerOffset = Register.CreateRegister(_builder, originOffset, _priority);
            var requestOffset = Request.CreateRequest(_builder, Command.Register, registerOffset.Value);
            _builder.Finish(requestOffset.Value);
            SendFinishedMessage();
        }

        /// <summary>
        /// Copies the finished message after its 4 byte size header and sends both in a single write.
        /// </summary>
        private void SendFinishedMessage()
        {
            ByteBuffer data = _builder.DataBuffer;
            int start = data.Position;
            int size = data.Length - start;
            if ( _sendBuffer.Length < size + 4 )
                _sendBuffer = new byte[Math.Max(size + 4, _sendBuffer.Length * 2)];

            _sendBuffer[0] = (byte) (size >> 24);
            _sendBuffer[1] = (byte) (size >> 16);
            _sendBuffer[2] = (byte) (size >> 8);
            _sendBuffer[3] = (byte) size;
            ArraySegment<byte> message = data.ToArraySegment(start, size);
            Buffer.BlockCopy(message.Array, message.Offset, _sendBuffer, 4, size);
            WriteMessage(_sendBuffer, size + 4);
        }

        public override string ToString()
        {
            return $"FlatBuffers {_host}:{_port} (priority {_priority})";
        }
    }
}
