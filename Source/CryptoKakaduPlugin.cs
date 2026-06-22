/*
Copyright (C) CheshirCa 2026 https://t.me/cheshircanest

Non-commercial use only.
Modification and redistribution allowed only for non-commercial purposes.
Commercial use, resale, or inclusion in paid products/services is prohibited.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND.
*/

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Ports;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

using KeePass.Plugins;
using KeePassLib;
using KeePassLib.Security;

namespace CryptoKakaduKeePassPlugin
{
    public sealed class CryptoKakaduKeePassPluginExt : Plugin
    {
        private IPluginHost m_host;

        private ToolStripMenuItem m_root;
        private ToolStripMenuItem m_exportKkd;
        private ToolStripMenuItem m_importKkd;
        private ToolStripMenuItem m_exportDevice;
        private ToolStripMenuItem m_importDevice;

        private readonly HashSet<PwGroup> visited = new HashSet<PwGroup>();

        public override bool Initialize(IPluginHost host)
        {
            if (host == null) return false;

            m_host = host;

            m_root = new ToolStripMenuItem("Crypto Kakadu");
            m_exportKkd = new ToolStripMenuItem("Export KKD");
            m_importKkd = new ToolStripMenuItem("Import KKD");
            m_exportDevice = new ToolStripMenuItem("Export to Device");
            m_importDevice = new ToolStripMenuItem("Import from Device");

            m_exportKkd.Click += ExportKkd;
            m_importKkd.Click += ImportKkd;
            m_exportDevice.Click += ExportDevice;
            m_importDevice.Click += ImportDevice;

            m_root.DropDownItems.Add(m_exportKkd);
            m_root.DropDownItems.Add(m_importKkd);
            m_root.DropDownItems.Add(new ToolStripSeparator());
            m_root.DropDownItems.Add(m_exportDevice);
            m_root.DropDownItems.Add(m_importDevice);

            m_host.MainWindow.ToolsMenu.DropDownItems.Add(m_root);

            return true;
        }

        public override void Terminate()
        {
            if (m_exportKkd != null) m_exportKkd.Click -= ExportKkd;
            if (m_importKkd != null) m_importKkd.Click -= ImportKkd;
            if (m_exportDevice != null) m_exportDevice.Click -= ExportDevice;
            if (m_importDevice != null) m_importDevice.Click -= ImportDevice;

            if (m_host != null && m_root != null)
                m_host.MainWindow.ToolsMenu.DropDownItems.Remove(m_root);
        }

        // ================= KKD EXPORT =================
        private void ExportKkd(object sender, EventArgs e)
        {
            string pin = AskPin("Export KKD", "Enter the password/PIN for the exported .kkd file.", GetExportScopeText());
            if (pin == null) return;

            List<Group> groups;
            List<Record> records;
            if (!BuildExportModel(out groups, out records)) return;

            byte[] jsonBytes = Encoding.UTF8.GetBytes(BuildJson(groups, records));

            byte[] key = DeriveKey(pin);
            SaveBytes(Encrypt(jsonBytes, key), "kkd");
        }

        // ================= KKD IMPORT =================
        private void ImportKkd(object sender, EventArgs e)
        {
            string fileName;
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Filter = "kkd|*.kkd|All files|*.*";
                if (d.ShowDialog() != DialogResult.OK) return;
                fileName = d.FileName;
            }

            string pin = AskPin("Import KKD", "Enter the password/PIN used to encrypt this .kkd file.", "File: " + fileName);
            if (pin == null) return;

            string json;
            try
            {
                json = Encoding.UTF8.GetString(Decrypt(File.ReadAllBytes(fileName), DeriveKey(pin)));
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not decrypt KKD file: " + ex.Message, "Crypto Kakadu",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            List<Group> groups;
            List<Record> records;
            string error;
            if (!ParseKakaduJson(json, out groups, out records, out error) ||
                !ValidateTree(groups, records, out error))
            {
                MessageBox.Show(error, "Crypto Kakadu import validation failed",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            if (!ImportModel(groups, records, out error))
            {
                MessageBox.Show(error, "Crypto Kakadu import failed",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // ================= DEVICE EXPORT =================
        private void ExportDevice(object sender, EventArgs e)
        {
            List<Group> groups;
            List<Record> records;
            if (!BuildExportModel(out groups, out records)) return;

            List<byte[]> rows;
            string error;
            if (!BuildDeviceRows(groups, records, out rows, out error))
            {
                MessageBox.Show(error, "Crypto Kakadu device export failed",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            if (rows.Count <= 0)
            {
                MessageBox.Show("Nothing to upload: selected branch contains no device rows.", "Crypto Kakadu",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string pin = AskDevicePin("Export to Device", "Enter the new 4-digit sync PIN for the device.", GetExportScopeText());
            if (pin == null) return;

            if (MessageBox.Show(
                "This will overwrite the data stored on the Crypto Kakadu device.\r\n\r\nContinue?",
                "Crypto Kakadu", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK)
                return;

            try
            {
                Cursor.Current = Cursors.WaitCursor;
                using (DeviceProgress progress = new DeviceProgress("Crypto Kakadu device export", m_host.MainWindow))
                {
                    progress.SetMarquee("Searching for device...");
                    string portName = FindDevicePort(progress);
                    UploadDeviceRows(portName, pin, rows, progress);
                    progress.Close();

                    MessageBox.Show(
                        "Upload complete.\r\nPort: " + portName + "\r\nRows: " + rows.Count.ToString(CultureInfo.InvariantCulture),
                        "Crypto Kakadu", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Crypto Kakadu device export failed",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                Cursor.Current = Cursors.Default;
            }
        }

        // ================= DEVICE IMPORT =================
        private void ImportDevice(object sender, EventArgs e)
        {
            string pin = AskDevicePin("Import from Device", "Enter the current 4-digit sync PIN for the device.", "COM port will be detected automatically.");
            if (pin == null) return;

            try
            {
                Cursor.Current = Cursors.WaitCursor;

                List<Group> groups;
                List<Record> records;
                string error;

                using (DeviceProgress progress = new DeviceProgress("Crypto Kakadu device import", m_host.MainWindow))
                {
                    progress.SetMarquee("Searching for device...");
                    string portName = FindDevicePort(progress);
                    int rowCount;
                    byte[] data = ReadDeviceRows(portName, pin, out rowCount, progress);
                    progress.SetMarquee("Parsing device rows...");
                    ParseDeviceRows(data, rowCount, out groups, out records);

                    if (!ValidateTree(groups, records, out error))
                    {
                        MessageBox.Show(error, "Crypto Kakadu device import failed",
                            MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }
                }

                if (!ImportModel(groups, records, out error))
                {
                    MessageBox.Show(error, "Crypto Kakadu device import failed",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Crypto Kakadu device import failed",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                Cursor.Current = Cursors.Default;
            }
        }

        // ================= SAFE TREE EXPORT =================
        private bool BuildExportModel(out List<Group> groups, out List<Record> records)
        {
            Reset();

            groups = new List<Group>();
            records = new List<Record>();

            PwGroup root = (m_host != null && m_host.Database != null) ? m_host.Database.RootGroup : null;
            if (root == null)
            {
                MessageBox.Show("KeePass database root group is not available.", "Crypto Kakadu",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }

            groups.Add(new Group { Id = 1, Pid = 0, Name = "Корневая папка" });

            int gid = 2;
            int rid = 1;

            PwGroup selected = (m_host.MainWindow != null) ? m_host.MainWindow.GetSelectedGroup() : null;
            if (selected != null && !object.ReferenceEquals(selected, root))
            {
                ExportGroup(selected, 1, groups, records, ref gid, ref rid);
            }
            else
            {
                foreach (PwEntry e in GetSortedEntries(root))
                    AddRecord(e, 1, records, ref rid);

                foreach (PwGroup g in GetSortedGroups(root))
                    ExportGroup(g, 1, groups, records, ref gid, ref rid);
            }

            string error;
            if (!ValidateTree(groups, records, out error))
            {
                MessageBox.Show(error, "Crypto Kakadu export validation failed",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }

            return true;
        }

        private string GetExportScopeText()
        {
            PwGroup root = (m_host != null && m_host.Database != null) ? m_host.Database.RootGroup : null;
            PwGroup selected = (m_host != null && m_host.MainWindow != null) ? m_host.MainWindow.GetSelectedGroup() : null;

            if (selected != null && root != null && !object.ReferenceEquals(selected, root))
                return "Top exported folder: " + (selected.Name ?? "");

            return "Export scope: entire KeePass database";
        }

        private void ExportGroup(
            PwGroup g,
            int pid,
            List<Group> groups,
            List<Record> records,
            ref int gid,
            ref int rid)
        {
            if (g == null) return;

            if (visited.Contains(g)) return;
            visited.Add(g);

            int id = gid++;

            groups.Add(new Group
            {
                Id = id,
                Pid = pid,
                Name = g.Name ?? ""
            });

            foreach (PwEntry e in GetSortedEntries(g))
                AddRecord(e, id, records, ref rid);

            foreach (PwGroup c in GetSortedGroups(g))
                ExportGroup(c, id, groups, records, ref gid, ref rid);
        }

        private void AddRecord(PwEntry e, int pid, List<Record> records, ref int rid)
        {
            if (e == null) return;

            records.Add(new Record
            {
                Id = rid++,
                Pid = pid,
                Name = e.Strings.ReadSafe(PwDefs.TitleField) ?? "",
                Login = e.Strings.ReadSafe(PwDefs.UserNameField) ?? "",
                Password = e.Strings.ReadSafe(PwDefs.PasswordField) ?? "",
                Url = e.Strings.ReadSafe(PwDefs.UrlField) ?? ""
            });
        }

        // ================= IMPORT MODEL =================
        private bool ImportModel(List<Group> groups, List<Record> records, out string error)
        {
            error = null;

            PwGroup dbRoot = (m_host != null && m_host.Database != null) ? m_host.Database.RootGroup : null;
            if (dbRoot == null)
            {
                error = "KeePass database root group is not available.";
                return false;
            }

            PwGroup importRoot = new PwGroup(true, true);
            importRoot.Name = "KKD import " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture);
            dbRoot.AddGroup(importRoot, true);

            Dictionary<int, Group> sourceGroups = new Dictionary<int, Group>();
            foreach (Group g in groups)
                sourceGroups[g.Id] = g;

            Dictionary<int, PwGroup> importedGroups = new Dictionary<int, PwGroup>();
            importedGroups[1] = importRoot;

            foreach (Group g in groups)
            {
                if (g.Id != 1 && !EnsureImportedGroup(g.Id, sourceGroups, importedGroups, importRoot, out error))
                    return false;
            }

            foreach (Record r in records)
            {
                PwGroup parent;
                if (!importedGroups.TryGetValue(r.Pid, out parent))
                {
                    error = "Missing imported parent group for record id=" + r.Id.ToString(CultureInfo.InvariantCulture);
                    return false;
                }

                PwEntry entry = new PwEntry(true, true);
                entry.Strings.Set(PwDefs.TitleField, new ProtectedString(false, r.Name ?? ""));
                entry.Strings.Set(PwDefs.UserNameField, new ProtectedString(false, r.Login ?? ""));
                entry.Strings.Set(PwDefs.PasswordField, new ProtectedString(true, r.Password ?? ""));
                entry.Strings.Set(PwDefs.UrlField, new ProtectedString(false, r.Url ?? ""));
                parent.AddEntry(entry, true);
            }

            m_host.Database.Modified = true;
            m_host.MainWindow.UpdateUI(false, null, true, null, true, null, true);

            MessageBox.Show(
                "Imported " + records.Count.ToString(CultureInfo.InvariantCulture) + " records and " +
                Math.Max(0, groups.Count - 1).ToString(CultureInfo.InvariantCulture) + " groups into '" +
                importRoot.Name + "'.",
                "Crypto Kakadu", MessageBoxButtons.OK, MessageBoxIcon.Information);

            return true;
        }

        private bool EnsureImportedGroup(
            int id,
            Dictionary<int, Group> sourceGroups,
            Dictionary<int, PwGroup> importedGroups,
            PwGroup importRoot,
            out string error)
        {
            error = null;

            if (importedGroups.ContainsKey(id)) return true;

            Group source;
            if (!sourceGroups.TryGetValue(id, out source))
            {
                error = "Missing source group id=" + id.ToString(CultureInfo.InvariantCulture);
                return false;
            }

            PwGroup parent;
            if (source.Pid == 1)
            {
                parent = importRoot;
            }
            else
            {
                if (!EnsureImportedGroup(source.Pid, sourceGroups, importedGroups, importRoot, out error))
                    return false;

                parent = importedGroups[source.Pid];
            }

            PwGroup group = new PwGroup(true, true);
            group.Name = source.Name ?? "";
            parent.AddGroup(group, true);
            importedGroups[id] = group;

            return true;
        }

        // ================= DEVICE ROWS =================
        private bool BuildDeviceRows(List<Group> groups, List<Record> records, out List<byte[]> rows, out string error)
        {
            rows = new List<byte[]>();
            error = null;

            int lastGroupId = 0;
            foreach (Group g in groups)
                if (g.Id > lastGroupId) lastGroupId = g.Id;

            foreach (Group g in groups)
            {
                if (g.Id == 1) continue;

                byte[] row = new byte[196];
                PutU16BE(row, 0, g.Id - 1);
                PutU16BE(row, 2, g.Pid - 1);
                if (!PutFixedField(row, 4, g.Name ?? "", 0, out error)) return false;
                rows.Add(row);
            }

            foreach (Record r in records)
            {
                if (string.IsNullOrEmpty(r.Login))
                {
                    error = "Device upload cannot safely encode records with an empty login field: " + (r.Name ?? "");
                    return false;
                }

                byte[] row = new byte[196];
                PutU16BE(row, 0, lastGroupId + r.Id - 1);
                PutU16BE(row, 2, r.Pid - 1);
                if (!PutFixedField(row, 4, r.Name ?? "", 0, out error)) return false;
                if (!PutFixedField(row, 52, r.Login ?? "", 0, out error)) return false;
                if (!PutFixedField(row, 100, r.Password ?? "", 0, out error)) return false;
                if (!PutFixedField(row, 148, r.Url ?? "", 0, out error)) return false;
                rows.Add(row);
            }

            return true;
        }

        private void ParseDeviceRows(byte[] data, int count, out List<Group> groups, out List<Record> records)
        {
            groups = new List<Group>();
            records = new List<Record>();

            int lastGroupId = 1;
            groups.Add(new Group { Id = 1, Pid = 0, Name = "Корневая папка" });

            for (int i = 0; i < count; i++)
            {
                int offset = i * 196;
                int deviceId = U16BE(data, offset);
                int devicePid = U16BE(data, offset + 2);

                if (data[offset + 52] == 0)
                {
                    Group g = new Group
                    {
                        Id = deviceId + 1,
                        Pid = devicePid + 1,
                        Name = DecodeFixedField(data, offset + 4)
                    };
                    groups.Add(g);
                    if (g.Id > lastGroupId) lastGroupId = g.Id;
                }
            }

            for (int i = 0; i < count; i++)
            {
                int offset = i * 196;
                if (data[offset + 52] != 0)
                {
                    int deviceId = U16BE(data, offset);
                    int devicePid = U16BE(data, offset + 2);
                    records.Add(new Record
                    {
                        Id = deviceId - lastGroupId + 1,
                        Pid = devicePid + 1,
                        Name = DecodeFixedField(data, offset + 4),
                        Login = DecodeFixedField(data, offset + 52),
                        Password = DecodeFixedField(data, offset + 100),
                        Url = DecodeFixedField(data, offset + 148)
                    });
                }
            }
        }

        private bool PutFixedField(byte[] row, int offset, string text, int symbol, out string error)
        {
            error = null;

            byte[] bytes = Encoding.GetEncoding(1251).GetBytes(text ?? "");
            if (bytes.Length > 48)
            {
                error = "Field is longer than 48 CP1251 bytes: " + text;
                return false;
            }

            Array.Copy(bytes, 0, row, offset, bytes.Length);
            if (bytes.Length < 47)
                row[offset + bytes.Length] = (byte)symbol;

            return true;
        }

        private string DecodeFixedField(byte[] row, int offset)
        {
            byte[] bytes = new byte[48];
            int count = 0;

            for (int i = 0; i < 48; i++)
            {
                byte b = row[offset + i];
                if (b != 0 && b != 9 && b != 10 && b != 14)
                    bytes[count++] = b;
            }

            return Encoding.GetEncoding(1251).GetString(bytes, 0, count);
        }

        private void PutU16BE(byte[] buffer, int offset, int value)
        {
            buffer[offset] = (byte)((value >> 8) & 0xFF);
            buffer[offset + 1] = (byte)(value & 0xFF);
        }

        private int U16BE(byte[] buffer, int offset)
        {
            return ((buffer[offset] & 0xFF) << 8) | (buffer[offset + 1] & 0xFF);
        }

        // ================= DEVICE SERIAL =================
        private string FindDevicePort(DeviceProgress progress)
        {
            foreach (string portName in SerialPort.GetPortNames())
            {
                if (progress != null) progress.SetMarquee("Probing " + portName + "...");
                if (ProbeDevicePort(portName))
                {
                    if (progress != null) progress.SetMarquee("Device found on " + portName + ".");
                    return portName;
                }
            }

            for (int i = 1; i <= 32; i++)
            {
                string portName = "COM" + i.ToString(CultureInfo.InvariantCulture);
                if (progress != null) progress.SetMarquee("Probing " + portName + "...");
                if (ProbeDevicePort(portName))
                {
                    if (progress != null) progress.SetMarquee("Device found on " + portName + ".");
                    return portName;
                }
            }

            throw new InvalidOperationException("Crypto Kakadu device was not found on COM1...COM32. Synchronization mode may be disabled on the device.");
        }

        private bool ProbeDevicePort(string portName)
        {
            try
            {
                byte[] reply = SendAsciiRead(portName, "cWAY", 256, 10);
                string text = Encoding.ASCII.GetString(reply);
                return text.IndexOf("PhiPass", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch
            {
                return false;
            }
        }

        private void UploadDeviceRows(string portName, string pin, List<byte[]> rows, DeviceProgress progress)
        {
            if (progress != null) progress.SetMarquee("Sending cSET to " + portName + "...");
            string reply = Encoding.ASCII.GetString(SendAsciiRead(portName, "cSET", 255, 50)).Trim();
            if (reply != "PIN")
                throw new InvalidOperationException("Expected PIN response to cSET, got: " + reply);

            if (progress != null) progress.SetMarquee("Sending sync PIN...");
            reply = SendPinWait(portName, pin, 50);
            if (reply != "OK")
                throw new InvalidOperationException("Expected OK response to device PIN, got: " + reply);

            if (progress != null) progress.SetMarquee("Sending row count...");
            SendCountByte(portName, (rows.Count >> 8) & 0xFF);
            SendCountByte(portName, rows.Count & 0xFF);
            SendRows(portName, rows, progress);
        }

        private byte[] ReadDeviceRows(string portName, string pin, out int rowCount, DeviceProgress progress)
        {
            if (progress != null) progress.SetMarquee("Reading row count from " + portName + "...");
            byte[] countReply = SendAsciiRead(portName, "cNUM", 256, 50);
            if (countReply.Length < 2)
                throw new InvalidOperationException("cNUM returned less than 2 bytes.");

            rowCount = U16BE(countReply, countReply.Length - 2);
            if (rowCount <= 0)
                throw new InvalidOperationException("Device returned 0 rows.");

            if (progress != null) progress.SetMarquee("Requesting device rows...");
            string reply = Encoding.ASCII.GetString(SendAsciiRead(portName, "cGET", 255, 50)).Trim();
            if (reply != "PIN")
                throw new InvalidOperationException("Expected PIN response to cGET, got: " + reply);

            int total = rowCount * 196;
            byte[] data = new byte[total];

            using (SerialPort port = OpenDevicePort(portName))
            {
                if (progress != null) progress.Set(0, total, "Sending sync PIN...");
                byte[] pinBytes = Encoding.ASCII.GetBytes(pin);
                port.Write(pinBytes, 0, pinBytes.Length);

                int got = 0;
                int emptyLoops = 0;
                while (got < total)
                {
                    int n = port.BytesToRead;
                    if (n <= 0)
                    {
                        System.Threading.Thread.Sleep(100);
                        emptyLoops++;
                        if (emptyLoops >= 100)
                            throw new TimeoutException("Read timeout, got " + got.ToString(CultureInfo.InvariantCulture) + " of " + total.ToString(CultureInfo.InvariantCulture) + " bytes.");
                        continue;
                    }

                    emptyLoops = 0;
                    if (n > total - got) n = total - got;
                    got += port.Read(data, got, n);
                    if (progress != null) progress.Set(got, total, "Reading device data " + got.ToString(CultureInfo.InvariantCulture) + "/" + total.ToString(CultureInfo.InvariantCulture) + " bytes...");
                }
            }

            return data;
        }

        private byte[] SendAsciiRead(string portName, string command, int maxLen, int attempts)
        {
            using (SerialPort port = OpenDevicePort(portName))
            {
                byte[] cmd = Encoding.ASCII.GetBytes(command);
                port.Write(cmd, 0, cmd.Length);

                for (int i = 0; i <= attempts; i++)
                {
                    System.Threading.Thread.Sleep(100);
                    int n = port.BytesToRead;
                    if (n > 0)
                    {
                        if (n > maxLen) n = maxLen;
                        byte[] reply = new byte[n];
                        int read = port.Read(reply, 0, n);
                        if (read == reply.Length) return reply;

                        byte[] trimmed = new byte[read];
                        Array.Copy(reply, trimmed, read);
                        return trimmed;
                    }
                }
            }

            return new byte[0];
        }

        private string SendPinWait(string portName, string pin, int attempts)
        {
            using (SerialPort port = OpenDevicePort(portName))
            {
                byte[] bytes = Encoding.ASCII.GetBytes(pin);
                port.Write(bytes, 0, bytes.Length);

                for (int i = 0; i <= attempts; i++)
                {
                    System.Threading.Thread.Sleep(100);
                    int n = port.BytesToRead;
                    if (n > 0)
                    {
                        byte[] reply = new byte[Math.Min(n, 255)];
                        int read = port.Read(reply, 0, reply.Length);
                        return Encoding.ASCII.GetString(reply, 0, read).Trim();
                    }
                }
            }

            throw new TimeoutException("No response to device PIN.");
        }

        private void SendCountByte(string portName, int value)
        {
            using (SerialPort port = OpenDevicePort(portName))
            {
                port.Write(new byte[] { (byte)(value & 0xFF) }, 0, 1);

                for (int i = 0; i < 50; i++)
                {
                    System.Threading.Thread.Sleep(100);
                    if (port.BytesToRead > 0)
                    {
                        int reply = port.ReadByte();
                        if (reply != (value & 0xFF))
                            throw new InvalidOperationException("Count byte echo mismatch.");
                        return;
                    }
                }
            }

            throw new TimeoutException("No echo for count byte.");
        }

        private void SendRows(string portName, List<byte[]> rows, DeviceProgress progress)
        {
            using (SerialPort port = OpenDevicePort(portName))
            {
                if (progress != null) progress.Set(0, rows.Count, "Uploading rows...");
                for (int r = 0; r < rows.Count; r++)
                {
                    if (progress != null) progress.Set(r, rows.Count, "Uploading row " + (r + 1).ToString(CultureInfo.InvariantCulture) + "/" + rows.Count.ToString(CultureInfo.InvariantCulture) + "...");
                    byte[] row = rows[r];
                    for (int i = 0; i < row.Length; i++)
                    {
                        port.BreakState = true;
                        port.BreakState = false;
                        port.Write(row, i, 1);
                    }

                    bool acked = false;
                    for (int attempt = 0; attempt < 200; attempt++)
                    {
                        System.Threading.Thread.Sleep(50);
                        if (port.BytesToRead > 0)
                        {
                            port.ReadByte();
                            acked = true;
                            break;
                        }
                    }

                    if (!acked)
                        throw new TimeoutException("No ACK after row " + (r + 1).ToString(CultureInfo.InvariantCulture));

                    if (progress != null) progress.Set(r + 1, rows.Count, "Uploaded row " + (r + 1).ToString(CultureInfo.InvariantCulture) + "/" + rows.Count.ToString(CultureInfo.InvariantCulture) + ".");
                }
            }
        }

        private SerialPort OpenDevicePort(string portName)
        {
            SerialPort port = new SerialPort(portName, 115200, Parity.None, 8, StopBits.One);
            port.Handshake = Handshake.None;
            port.ReadTimeout = 1000;
            port.WriteTimeout = 1000;
            port.DtrEnable = false;
            port.RtsEnable = false;
            port.Open();
            port.DiscardInBuffer();
            port.DiscardOutBuffer();
            port.DtrEnable = false;
            port.RtsEnable = false;
            return port;
        }

        // ================= JSON EXPORT =================
        private string BuildJson(List<Group> g, List<Record> r)
        {
            StringBuilder sb = new StringBuilder();

            sb.Append("{\"records\":[");

            for (int i = 0; i < r.Count; i++)
            {
                if (i > 0) sb.Append(",");

                Record x = r[i];

                sb.Append("{");
                sb.Append("\"id\":").Append(x.Id).Append(",");
                sb.Append("\"pid\":").Append(x.Pid).Append(",");
                sb.Append("\"name\":\"").Append(E(x.Name)).Append("\",");
                sb.Append("\"login\":\"").Append(E(x.Login)).Append("\",");
                sb.Append("\"password\":\"").Append(E(x.Password)).Append("\",");
                sb.Append("\"url\":\"").Append(E(x.Url)).Append("\",");
                sb.Append("\"loginSymbol\":\"NONE\",");
                sb.Append("\"passwordSymbol\":\"NONE\",");
                sb.Append("\"urlSymbol\":\"NONE\"");
                sb.Append("}");
            }

            sb.Append("],\"groups\":[");

            for (int i = 0; i < g.Count; i++)
            {
                if (i > 0) sb.Append(",");

                Group x = g[i];

                sb.Append("{");
                sb.Append("\"id\":").Append(x.Id).Append(",");
                sb.Append("\"pid\":").Append(x.Pid).Append(",");
                sb.Append("\"name\":\"").Append(E(x.Name)).Append("\"");
                sb.Append("}");
            }

            sb.Append("]}");

            return sb.ToString();
        }

        private string E(string s)
        {
            if (s == null) return "";

            StringBuilder sb = new StringBuilder(s.Length);
            foreach (char ch in s)
            {
                switch (ch)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (ch < 0x20)
                            sb.Append("\\u").Append(((int)ch).ToString("x4", CultureInfo.InvariantCulture));
                        else
                            sb.Append(ch);
                        break;
                }
            }

            return sb.ToString();
        }

        // ================= JSON IMPORT =================
        private bool ParseKakaduJson(string json, out List<Group> groups, out List<Record> records, out string error)
        {
            groups = new List<Group>();
            records = new List<Record>();
            error = null;

            object rootValue;
            JsonParser parser = new JsonParser(json);
            if (!parser.Parse(out rootValue, out error)) return false;

            Dictionary<string, object> root = rootValue as Dictionary<string, object>;
            if (root == null)
            {
                error = "JSON root must be an object.";
                return false;
            }

            List<object> jsonGroups;
            List<object> jsonRecords;
            if (!GetArray(root, "groups", out jsonGroups, out error) ||
                !GetArray(root, "records", out jsonRecords, out error))
                return false;

            foreach (object item in jsonGroups)
            {
                Dictionary<string, object> obj = item as Dictionary<string, object>;
                if (obj == null)
                {
                    error = "Group item must be an object.";
                    return false;
                }

                Group g = new Group();
                if (!GetInt(obj, "id", out g.Id, out error) ||
                    !GetInt(obj, "pid", out g.Pid, out error) ||
                    !GetString(obj, "name", out g.Name, out error))
                    return false;

                groups.Add(g);
            }

            foreach (object item in jsonRecords)
            {
                Dictionary<string, object> obj = item as Dictionary<string, object>;
                if (obj == null)
                {
                    error = "Record item must be an object.";
                    return false;
                }

                Record r = new Record();
                if (!GetInt(obj, "id", out r.Id, out error) ||
                    !GetInt(obj, "pid", out r.Pid, out error) ||
                    !GetString(obj, "name", out r.Name, out error) ||
                    !GetString(obj, "login", out r.Login, out error) ||
                    !GetString(obj, "password", out r.Password, out error) ||
                    !GetString(obj, "url", out r.Url, out error))
                    return false;

                records.Add(r);
            }

            return true;
        }

        private bool GetArray(Dictionary<string, object> obj, string name, out List<object> value, out string error)
        {
            error = null;
            value = null;

            object raw;
            if (!obj.TryGetValue(name, out raw))
            {
                error = "Missing JSON array: " + name;
                return false;
            }

            value = raw as List<object>;
            if (value == null)
            {
                error = "JSON member must be an array: " + name;
                return false;
            }

            return true;
        }

        private bool GetInt(Dictionary<string, object> obj, string name, out int value, out string error)
        {
            error = null;
            value = 0;

            object raw;
            if (!obj.TryGetValue(name, out raw))
            {
                error = "Missing JSON number: " + name;
                return false;
            }

            if (!(raw is int))
            {
                error = "JSON member must be a number: " + name;
                return false;
            }

            value = (int)raw;
            return true;
        }

        private bool GetString(Dictionary<string, object> obj, string name, out string value, out string error)
        {
            error = null;
            value = "";

            object raw;
            if (!obj.TryGetValue(name, out raw))
            {
                error = "Missing JSON string: " + name;
                return false;
            }

            value = raw as string;
            if (value == null)
            {
                error = "JSON member must be a string: " + name;
                return false;
            }

            return true;
        }

        // ================= TREE VALIDATION =================
        private bool ValidateTree(List<Group> groups, List<Record> records, out string error)
        {
            error = null;

            HashSet<int> groupIds = new HashSet<int>();
            foreach (Group g in groups)
            {
                if (!groupIds.Add(g.Id))
                {
                    error = "Duplicate group id: " + g.Id.ToString(CultureInfo.InvariantCulture);
                    return false;
                }
            }

            if (!groupIds.Contains(1))
            {
                error = "Synthetic root group id=1 is missing.";
                return false;
            }

            foreach (Group g in groups)
            {
                if (g.Id == 1)
                {
                    if (g.Pid != 0)
                    {
                        error = "Synthetic root group must have pid=0.";
                        return false;
                    }
                }
                else if (!groupIds.Contains(g.Pid))
                {
                    error = "Orphan group id=" + g.Id.ToString(CultureInfo.InvariantCulture);
                    return false;
                }
            }

            HashSet<int> recordIds = new HashSet<int>();
            foreach (Record r in records)
            {
                if (!recordIds.Add(r.Id))
                {
                    error = "Duplicate record id: " + r.Id.ToString(CultureInfo.InvariantCulture);
                    return false;
                }

                if (!groupIds.Contains(r.Pid))
                {
                    error = "Orphan record id=" + r.Id.ToString(CultureInfo.InvariantCulture);
                    return false;
                }
            }

            Dictionary<int, int> parentById = new Dictionary<int, int>();
            foreach (Group g in groups)
                parentById[g.Id] = g.Pid;

            foreach (Group g in groups)
            {
                HashSet<int> chain = new HashSet<int>();
                int id = g.Id;

                while (id != 0)
                {
                    if (!chain.Add(id))
                    {
                        error = "Cycle detected at group id=" + id.ToString(CultureInfo.InvariantCulture);
                        return false;
                    }

                    int next;
                    if (!parentById.TryGetValue(id, out next))
                    {
                        error = "Broken parent chain at group id=" + id.ToString(CultureInfo.InvariantCulture);
                        return false;
                    }

                    id = next;
                }
            }

            return true;
        }

        // ================= AES =================
        private byte[] DeriveKey(string pin)
        {
            using (SHA256 sha = SHA256.Create())
            {
                return sha.ComputeHash(Encoding.UTF8.GetBytes(pin));
            }
        }

        private byte[] Encrypt(byte[] data, byte[] key)
        {
            using (Aes a = Aes.Create())
            {
                a.Key = key;
                a.Mode = CipherMode.ECB;
                a.Padding = PaddingMode.PKCS7;

                return a.CreateEncryptor().TransformFinalBlock(data, 0, data.Length);
            }
        }

        private byte[] Decrypt(byte[] data, byte[] key)
        {
            using (Aes a = Aes.Create())
            {
                a.Key = key;
                a.Mode = CipherMode.ECB;
                a.Padding = PaddingMode.PKCS7;

                return a.CreateDecryptor().TransformFinalBlock(data, 0, data.Length);
            }
        }

        private void Reset()
        {
            visited.Clear();
        }

        private string AskPin(string title, string prompt, string context)
        {
            using (Form f = new Form())
            using (Label promptLabel = new Label())
            using (Label fileLabel = new Label())
            using (Label pinLabel = new Label())
            using (TextBox t = new TextBox())
            using (Button ok = new Button())
            using (Button cancel = new Button())
            {
                f.Text = title;
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.StartPosition = FormStartPosition.Manual;
                f.MinimizeBox = false;
                f.MaximizeBox = false;
                f.ShowInTaskbar = false;
                f.ClientSize = new System.Drawing.Size(430, string.IsNullOrEmpty(context) ? 150 : 185);

                promptLabel.Text = prompt;
                promptLabel.Left = 12;
                promptLabel.Top = 12;
                promptLabel.Width = 400;
                promptLabel.Height = 34;

                int nextTop = 50;
                if (!string.IsNullOrEmpty(context))
                {
                    fileLabel.Text = context;
                    fileLabel.Left = 12;
                    fileLabel.Top = nextTop;
                    fileLabel.Width = 400;
                    fileLabel.Height = 34;
                    fileLabel.AutoEllipsis = true;
                    f.Controls.Add(fileLabel);
                    nextTop += 40;
                }

                pinLabel.Text = "Password/PIN:";
                pinLabel.Left = 12;
                pinLabel.Top = nextTop + 4;
                pinLabel.Width = 95;

                t.PasswordChar = '*';
                t.Left = 112;
                t.Top = nextTop;
                t.Width = 300;

                ok.Text = "OK";
                ok.DialogResult = DialogResult.OK;
                ok.Left = 256;
                ok.Top = f.ClientSize.Height - 38;
                ok.Width = 75;

                cancel.Text = "Cancel";
                cancel.DialogResult = DialogResult.Cancel;
                cancel.Left = 337;
                cancel.Top = f.ClientSize.Height - 38;
                cancel.Width = 75;

                f.Controls.Add(promptLabel);
                f.Controls.Add(pinLabel);
                f.Controls.Add(t);
                f.Controls.Add(ok);
                f.Controls.Add(cancel);
                f.AcceptButton = ok;
                f.CancelButton = cancel;

                CenterFormOnKeePass(f);
                return f.ShowDialog(m_host.MainWindow) == DialogResult.OK ? t.Text : null;
            }
        }

        private void CenterFormOnKeePass(Form form)
        {
            Form owner = m_host != null ? m_host.MainWindow : null;
            CenterFormOnOwner(form, owner);
        }

        private static void CenterFormOnOwner(Form form, Form owner)
        {
            if (form == null) return;

            System.Drawing.Rectangle area;
            if (owner != null && !owner.IsDisposed && owner.Visible)
                area = owner.Bounds;
            else
                area = Screen.PrimaryScreen.WorkingArea;

            int left = area.Left + (area.Width - form.Width) / 2;
            int top = area.Top + (area.Height - form.Height) / 2;
            form.Location = new System.Drawing.Point(Math.Max(area.Left, left), Math.Max(area.Top, top));
        }

        private string AskDevicePin(string title, string prompt, string context)
        {
            while (true)
            {
                string pin = AskPin(title, prompt + "\r\nThe device sync PIN must contain exactly 4 characters.", context);
                if (pin == null) return null;
                if (pin.Length == 4) return pin;

                MessageBox.Show("Device sync PIN must contain exactly 4 characters.", "Crypto Kakadu",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void SaveBytes(byte[] b, string ext)
        {
            using (SaveFileDialog d = new SaveFileDialog())
            {
                d.Filter = ext + "|*." + ext;
                if (d.ShowDialog() != DialogResult.OK) return;
                File.WriteAllBytes(d.FileName, b);
            }
        }

        private List<PwGroup> GetSortedGroups(PwGroup parent)
        {
            List<PwGroup> list = new List<PwGroup>();
            if (parent != null)
            {
                foreach (PwGroup g in parent.Groups)
                {
                    if (g != null) list.Add(g);
                }
            }

            list.Sort(CompareGroups);
            return list;
        }

        private List<PwEntry> GetSortedEntries(PwGroup parent)
        {
            List<PwEntry> list = new List<PwEntry>();
            if (parent != null)
            {
                foreach (PwEntry e in parent.Entries)
                {
                    if (e != null) list.Add(e);
                }
            }

            list.Sort(CompareEntries);
            return list;
        }

        private int CompareGroups(PwGroup a, PwGroup b)
        {
            int c = string.CompareOrdinal(a.Name ?? "", b.Name ?? "");
            if (c != 0) return c;

            return string.CompareOrdinal(GetUuid(a), GetUuid(b));
        }

        private int CompareEntries(PwEntry a, PwEntry b)
        {
            int c = string.CompareOrdinal(
                a.Strings.ReadSafe(PwDefs.TitleField) ?? "",
                b.Strings.ReadSafe(PwDefs.TitleField) ?? "");
            if (c != 0) return c;

            return string.CompareOrdinal(GetUuid(a), GetUuid(b));
        }

        private string GetUuid(PwGroup g)
        {
            return (g != null && g.Uuid != null) ? g.Uuid.ToHexString() : "";
        }

        private string GetUuid(PwEntry e)
        {
            return (e != null && e.Uuid != null) ? e.Uuid.ToHexString() : "";
        }

        private class Group { public int Id; public int Pid; public string Name; }
        private class Record { public int Id; public int Pid; public string Name; public string Login; public string Password; public string Url; }

        private sealed class DeviceProgress : IDisposable
        {
            private readonly Form form;
            private readonly Label label;
            private readonly ProgressBar progress;

            public DeviceProgress(string title, Form owner)
            {
                form = new Form();
                form.Text = title;
                form.FormBorderStyle = FormBorderStyle.FixedDialog;
                form.StartPosition = FormStartPosition.Manual;
                form.MinimizeBox = false;
                form.MaximizeBox = false;
                form.ShowInTaskbar = false;
                form.ControlBox = false;
                form.ClientSize = new System.Drawing.Size(430, 96);

                label = new Label();
                label.Left = 12;
                label.Top = 12;
                label.Width = 405;
                label.Height = 34;
                label.AutoEllipsis = true;

                progress = new ProgressBar();
                progress.Left = 12;
                progress.Top = 52;
                progress.Width = 405;
                progress.Height = 22;
                progress.Minimum = 0;
                progress.Maximum = 100;

                form.Controls.Add(label);
                form.Controls.Add(progress);
                CenterFormOnOwner(form, owner);
                form.Show(owner);
                form.Update();
                Application.DoEvents();
            }

            public void SetMarquee(string text)
            {
                if (form.IsDisposed) return;

                label.Text = text;
                progress.Style = ProgressBarStyle.Marquee;
                progress.MarqueeAnimationSpeed = 30;
                form.Update();
                Application.DoEvents();
            }

            public void Set(int value, int maximum, string text)
            {
                if (form.IsDisposed) return;

                if (maximum <= 0) maximum = 1;
                if (value < 0) value = 0;
                if (value > maximum) value = maximum;

                progress.Style = ProgressBarStyle.Continuous;
                progress.MarqueeAnimationSpeed = 0;
                progress.Maximum = maximum;
                progress.Value = value;
                label.Text = text;
                form.Update();
                Application.DoEvents();
            }

            public void Close()
            {
                if (!form.IsDisposed)
                    form.Close();
            }

            public void Dispose()
            {
                if (!form.IsDisposed)
                    form.Close();

                progress.Dispose();
                label.Dispose();
                form.Dispose();
            }
        }

        private sealed class JsonParser
        {
            private readonly string text;
            private int pos;

            public JsonParser(string text)
            {
                this.text = text ?? "";
            }

            public bool Parse(out object value, out string error)
            {
                value = null;
                error = null;

                SkipWhite();
                if (!ParseValue(out value, out error)) return false;
                SkipWhite();

                if (pos != text.Length)
                {
                    error = "Unexpected trailing JSON data at position " + pos.ToString(CultureInfo.InvariantCulture);
                    return false;
                }

                return true;
            }

            private bool ParseValue(out object value, out string error)
            {
                value = null;
                error = null;
                SkipWhite();

                if (pos >= text.Length)
                {
                    error = "Unexpected end of JSON.";
                    return false;
                }

                char ch = text[pos];
                if (ch == '{') return ParseObject(out value, out error);
                if (ch == '[') return ParseArray(out value, out error);
                if (ch == '"')
                {
                    string s;
                    if (!ParseString(out s, out error)) return false;
                    value = s;
                    return true;
                }
                if (ch == '-' || (ch >= '0' && ch <= '9'))
                {
                    int n;
                    if (!ParseInt(out n, out error)) return false;
                    value = n;
                    return true;
                }

                error = "Unsupported JSON value at position " + pos.ToString(CultureInfo.InvariantCulture);
                return false;
            }

            private bool ParseObject(out object value, out string error)
            {
                value = null;
                error = null;

                Dictionary<string, object> obj = new Dictionary<string, object>();
                pos++;
                SkipWhite();

                if (TryConsume('}'))
                {
                    value = obj;
                    return true;
                }

                while (true)
                {
                    string name;
                    if (!ParseString(out name, out error)) return false;

                    SkipWhite();
                    if (!TryConsume(':'))
                    {
                        error = "Expected ':' at position " + pos.ToString(CultureInfo.InvariantCulture);
                        return false;
                    }

                    object memberValue;
                    if (!ParseValue(out memberValue, out error)) return false;
                    obj[name] = memberValue;

                    SkipWhite();
                    if (TryConsume('}'))
                    {
                        value = obj;
                        return true;
                    }

                    if (!TryConsume(','))
                    {
                        error = "Expected ',' or '}' at position " + pos.ToString(CultureInfo.InvariantCulture);
                        return false;
                    }

                    SkipWhite();
                }
            }

            private bool ParseArray(out object value, out string error)
            {
                value = null;
                error = null;

                List<object> list = new List<object>();
                pos++;
                SkipWhite();

                if (TryConsume(']'))
                {
                    value = list;
                    return true;
                }

                while (true)
                {
                    object item;
                    if (!ParseValue(out item, out error)) return false;
                    list.Add(item);

                    SkipWhite();
                    if (TryConsume(']'))
                    {
                        value = list;
                        return true;
                    }

                    if (!TryConsume(','))
                    {
                        error = "Expected ',' or ']' at position " + pos.ToString(CultureInfo.InvariantCulture);
                        return false;
                    }
                }
            }

            private bool ParseString(out string value, out string error)
            {
                value = null;
                error = null;

                if (!TryConsume('"'))
                {
                    error = "Expected string at position " + pos.ToString(CultureInfo.InvariantCulture);
                    return false;
                }

                StringBuilder sb = new StringBuilder();
                while (pos < text.Length)
                {
                    char ch = text[pos++];
                    if (ch == '"')
                    {
                        value = sb.ToString();
                        return true;
                    }

                    if (ch != '\\')
                    {
                        sb.Append(ch);
                        continue;
                    }

                    if (pos >= text.Length)
                    {
                        error = "Unterminated JSON escape.";
                        return false;
                    }

                    char esc = text[pos++];
                    switch (esc)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (pos + 4 > text.Length)
                            {
                                error = "Invalid JSON unicode escape.";
                                return false;
                            }

                            string hex = text.Substring(pos, 4);
                            int code;
                            if (!int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                            {
                                error = "Invalid JSON unicode escape: " + hex;
                                return false;
                            }

                            sb.Append((char)code);
                            pos += 4;
                            break;
                        default:
                            error = "Invalid JSON escape: \\" + esc;
                            return false;
                    }
                }

                error = "Unterminated JSON string.";
                return false;
            }

            private bool ParseInt(out int value, out string error)
            {
                value = 0;
                error = null;

                int start = pos;
                if (pos < text.Length && text[pos] == '-') pos++;

                if (pos >= text.Length || text[pos] < '0' || text[pos] > '9')
                {
                    error = "Invalid JSON number at position " + start.ToString(CultureInfo.InvariantCulture);
                    return false;
                }

                while (pos < text.Length && text[pos] >= '0' && text[pos] <= '9')
                    pos++;

                string raw = text.Substring(start, pos - start);
                if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
                {
                    error = "Invalid JSON integer: " + raw;
                    return false;
                }

                return true;
            }

            private void SkipWhite()
            {
                while (pos < text.Length)
                {
                    char ch = text[pos];
                    if (ch != ' ' && ch != '\t' && ch != '\r' && ch != '\n') return;
                    pos++;
                }
            }

            private bool TryConsume(char ch)
            {
                if (pos < text.Length && text[pos] == ch)
                {
                    pos++;
                    return true;
                }

                return false;
            }
        }
    }
}
