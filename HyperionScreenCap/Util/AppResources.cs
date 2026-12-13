using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;

namespace HyperionScreenCap
{
    /// <summary>
    /// Icons and texts embedded in the executable.
    /// </summary>
    internal static class AppResources
    {
        private static readonly Dictionary<string, Icon> ICONS = new Dictionary<string, Icon>();

        public static Icon HyperionEnabled => GetIcon("Hyperion-enabled.ico");
        public static Icon HyperionDisabled => GetIcon("Hyperion-disabled.ico");
        public static Icon EnableCapture => GetIcon("enable_capture.ico");
        public static Icon DisableCapture => GetIcon("disable_capture.ico");
        public static Icon Gear => GetIcon("gear.ico");
        public static Icon Cross => GetIcon("cross.ico");
        public static Icon Donate => GetIcon("donate.ico");

        public static string LogConfiguration
        {
            get
            {
                using ( Stream stream = OpenResource("LogConfiguration.xml") )
                using ( var reader = new StreamReader(stream) )
                {
                    return reader.ReadToEnd();
                }
            }
        }

        private static Icon GetIcon(string name)
        {
            lock ( ICONS )
            {
                if ( !ICONS.TryGetValue(name, out Icon icon) )
                {
                    using ( Stream stream = OpenResource(name) )
                    {
                        icon = new Icon(stream);
                    }
                    ICONS[name] = icon;
                }
                return icon;
            }
        }

        private static Stream OpenResource(string name)
        {
            string resourceName = "HyperionScreenCap.Resources." + name;
            Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName);
            if ( stream == null )
                throw new InvalidOperationException($"Missing embedded resource {resourceName}");
            return stream;
        }
    }
}
