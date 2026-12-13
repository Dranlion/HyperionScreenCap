namespace HyperionScreenCap.Model
{
    public class HyperionServer
    {
        public const int MIN_PRIORITY = 100;
        public const int MAX_PRIORITY = 199;
        public const int DEFAULT_PRIORITY = 110;
        public const int DEFAULT_MESSAGE_DURATION = 1500;
        public const int DEFAULT_FLATBUFFERS_PORT = 19400;
        public const int DEFAULT_PROTOBUF_PORT = 19445;

        public HyperionServerProtocol Protocol { get; set; } = HyperionServerProtocol.FLAT_BUFFERS;
        public string Host { get; set; }
        public int Port { get; set; } = DEFAULT_FLATBUFFERS_PORT;
        public int Priority { get; set; } = DEFAULT_PRIORITY;
        public int MessageDuration { get; set; } = DEFAULT_MESSAGE_DURATION;

        public static HyperionServer BuildUsingDefaultFbsSettings()
        {
            return new HyperionServer
            {
                Protocol = HyperionServerProtocol.FLAT_BUFFERS,
                Host = "",
                Port = DEFAULT_FLATBUFFERS_PORT,
                Priority = DEFAULT_PRIORITY,
                MessageDuration = DEFAULT_MESSAGE_DURATION
            };
        }

        public static int DefaultPort(HyperionServerProtocol protocol)
        {
            return protocol == HyperionServerProtocol.PROTOCOL_BUFFERS ? DEFAULT_PROTOBUF_PORT : DEFAULT_FLATBUFFERS_PORT;
        }

        public void Normalize()
        {
            Host = Host?.Trim() ?? "";
            if ( Port <= 0 || Port > 65535 )
                Port = DefaultPort(Protocol);
            if ( Priority < MIN_PRIORITY )
                Priority = MIN_PRIORITY;
            if ( Priority > MAX_PRIORITY )
                Priority = MAX_PRIORITY;
        }

        public HyperionServer DeepCopy()
        {
            return (HyperionServer) MemberwiseClone();
        }

        public override string ToString()
        {
            return $"{Host}:{Port}";
        }
    }
}
