using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace OrclFileExplorer
{
    // Metadata plus the volume and file ID guard against a replacement under the same name.
    sealed class ToolStamp
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Info
        {
            public uint Attributes, CreatedLo, CreatedHi, AccessLo, AccessHi, WrittenLo, WrittenHi;
            public uint Volume, SizeHi, SizeLo, Links, IndexHi, IndexLo;
        }
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetFileInformationByHandle(SafeFileHandle h, out Info i);
        readonly Info data;
        public readonly string Path;
        public long Size { get { return ((long)data.SizeHi << 32) | data.SizeLo; } }
        public long Time { get { return ((long)data.WrittenHi << 32) | data.WrittenLo; } }
        public ToolStamp(string path)
        {
            Path = path;
            FileAttributes attr = File.GetAttributes(path);
            if ((attr & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0 || ToolJob.Placeholder(attr))
                throw new IOException("Only regular local files are supported.");
            using (var s = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                if (!GetFileInformationByHandle(s.SafeFileHandle, out data))
                    throw new IOException("Cannot verify file identity.");
        }
        public void Verify(string path)
        {
            var now = new ToolStamp(path);
            if (data.IndexHi != now.data.IndexHi || data.IndexLo != now.data.IndexLo || data.Volume != now.data.Volume
                || data.CreatedHi != now.data.CreatedHi || data.CreatedLo != now.data.CreatedLo
                || data.Attributes != now.data.Attributes || Size != now.Size || Time != now.Time)
                throw new IOException("File changed. Preview again.");
        }
    }

    sealed class ToolRename
    {
        public ToolStamp Stamp;
        public string Old, New, Error;
        public bool Ready { get { return Error == null && Old != New; } }

        public static string Render(string name, string pattern, string find, string replace, int index)
        {
            string stem = Path.GetFileNameWithoutExtension(name);
            if (!string.IsNullOrEmpty(find)) stem = stem.Replace(find, replace ?? "");
            string result = Regex.Replace(string.IsNullOrWhiteSpace(pattern) ? "{name}" : pattern,
                @"\{name\}|#+", m => m.Value == "{name}" ? stem : index.ToString(new string('0', m.Length)));
            string full = result + Path.GetExtension(name);
            if (string.IsNullOrWhiteSpace(result) || full.Length > 255 || full.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                || full.EndsWith(".") || full.EndsWith(" ") ||
                Regex.IsMatch(full.Split('.')[0].TrimEnd(), @"^(CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|(?:COM|LPT)[0-9¹²³])$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                throw new ArgumentException("Invalid or reserved name.");
            return full;
        }

        public static List<ToolRename> Plan(IEnumerable<string> files, string pattern, string find, string replace, ToolJob job)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var list = new List<ToolRename>();
            foreach (string file in files)
            {
                job.Check();
                var r = new ToolRename { Old = file };
                list.Add(r);
                try
                {
                    r.Stamp = new ToolStamp(file);
                    r.New = Path.Combine(Path.GetDirectoryName(file), Render(Path.GetFileName(file), pattern, find, replace, list.Count));
                    if (!names.Add(r.New)) throw new IOException("Two files would receive the same name.");
                    r.Validate();
                }
                catch (Exception ex) { r.Error = ex.Message; }
            }
            return list;
        }

        public void Validate()
        {
            if (Error != null) throw new IOException(Error);
            Stamp.Verify(Old);
            if (Old != New && (File.Exists(New) || Directory.Exists(New)))
                throw new IOException("Destination exists.");
        }

        public ToolRename Move()
        {
            Validate();
            if (!Ready) throw new IOException("No change.");
            File.Move(Old, New); // never overwrite
            return new ToolRename { Old = New, New = Old, Stamp = Stamp };
        }
    }
}
