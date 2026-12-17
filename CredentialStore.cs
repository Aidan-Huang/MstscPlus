using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace MstscPlus
{
    /// <summary>
    /// Stores remembered per-host RDP passwords protected with Windows DPAPI (CurrentUser scope).
    /// Plaintext passwords are never written to disk.
    /// </summary>
    public static class CredentialStore
    {
        private static readonly byte[] AppEntropy = Encoding.UTF8.GetBytes("MstscPlus.DPAPI.CredentialStore.v1");

        private sealed class StoredEntry
        {
            public string HostKey;
            public string UserBase64;
            public string CipherBase64;
        }

        public static string GetDefaultStorePath()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(Path.Combine(appData, "MstscPlus"), "credentials.dat");
        }

        private static string NormalizeHostKey(string hostKey)
        {
            return (hostKey ?? string.Empty).Trim().ToLowerInvariant();
        }

        public static void Save(string hostKey, string userName, string password)
        {
            Save(hostKey, userName, password, GetDefaultStorePath());
        }

        public static void Save(string hostKey, string userName, string password, string filePath)
        {
            string key = NormalizeHostKey(hostKey);
            if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(password))
            {
                return;
            }

            byte[] plainBytes = Encoding.UTF8.GetBytes(password);
            byte[] cipherBytes = ProtectedData.Protect(plainBytes, AppEntropy, DataProtectionScope.CurrentUser);
            string cipherB64 = Convert.ToBase64String(cipherBytes);
            string userB64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(userName ?? string.Empty));

            List<StoredEntry> entries = ReadEntries(filePath);
            bool updated = false;
            for (int i = 0; i < entries.Count; i++)
            {
                if (string.Equals(entries[i].HostKey, key, StringComparison.OrdinalIgnoreCase))
                {
                    entries[i].UserBase64 = userB64;
                    entries[i].CipherBase64 = cipherB64;
                    updated = true;
                    break;
                }
            }
            if (!updated)
            {
                StoredEntry entry = new StoredEntry();
                entry.HostKey = key;
                entry.UserBase64 = userB64;
                entry.CipherBase64 = cipherB64;
                entries.Add(entry);
            }

            WriteEntries(filePath, entries);
        }

        public static bool TryLoad(string hostKey, out string userName, out string password)
        {
            return TryLoad(hostKey, out userName, out password, GetDefaultStorePath());
        }

        public static bool TryLoad(string hostKey, out string userName, out string password, string filePath)
        {
            userName = string.Empty;
            password = string.Empty;
            string key = NormalizeHostKey(hostKey);
            if (string.IsNullOrEmpty(key))
            {
                return false;
            }

            List<StoredEntry> entries = ReadEntries(filePath);
            for (int i = 0; i < entries.Count; i++)
            {
                if (string.Equals(entries[i].HostKey, key, StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        byte[] cipherBytes = Convert.FromBase64String(entries[i].CipherBase64);
                        byte[] plainBytes = ProtectedData.Unprotect(cipherBytes, AppEntropy, DataProtectionScope.CurrentUser);
                        password = Encoding.UTF8.GetString(plainBytes);

                        if (!string.IsNullOrEmpty(entries[i].UserBase64))
                        {
                            userName = Encoding.UTF8.GetString(Convert.FromBase64String(entries[i].UserBase64));
                        }
                        return true;
                    }
                    catch
                    {
                        return false;
                    }
                }
            }
            return false;
        }

        public static void Remove(string hostKey)
        {
            Remove(hostKey, GetDefaultStorePath());
        }

        public static void Remove(string hostKey, string filePath)
        {
            string key = NormalizeHostKey(hostKey);
            if (string.IsNullOrEmpty(key) || !File.Exists(filePath))
            {
                return;
            }

            List<StoredEntry> entries = ReadEntries(filePath);
            bool removed = false;
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                if (string.Equals(entries[i].HostKey, key, StringComparison.OrdinalIgnoreCase))
                {
                    entries.RemoveAt(i);
                    removed = true;
                }
            }
            if (removed)
            {
                WriteEntries(filePath, entries);
            }
        }

        public static bool HasSavedPassword(string hostKey)
        {
            string u;
            string p;
            return TryLoad(hostKey, out u, out p);
        }

        private static List<StoredEntry> ReadEntries(string filePath)
        {
            List<StoredEntry> list = new List<StoredEntry>();
            try
            {
                if (!File.Exists(filePath))
                {
                    return list;
                }
                string[] lines = File.ReadAllLines(filePath, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0)
                    {
                        continue;
                    }
                    string[] parts = line.Split('\t');
                    if (parts.Length < 3)
                    {
                        continue;
                    }
                    StoredEntry entry = new StoredEntry();
                    entry.HostKey = NormalizeHostKey(parts[0]);
                    entry.UserBase64 = parts[1].Trim();
                    entry.CipherBase64 = parts[2].Trim();
                    if (!string.IsNullOrEmpty(entry.HostKey) && !string.IsNullOrEmpty(entry.CipherBase64))
                    {
                        list.Add(entry);
                    }
                }
            }
            catch
            {
                // Return what could be parsed safely.
            }
            return list;
        }

        private static void WriteEntries(string filePath, List<StoredEntry> entries)
        {
            string dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            List<string> lines = new List<string>(entries.Count);
            for (int i = 0; i < entries.Count; i++)
            {
                lines.Add(string.Format("{0}\t{1}\t{2}", entries[i].HostKey, entries[i].UserBase64, entries[i].CipherBase64));
            }
            File.WriteAllLines(filePath, lines.ToArray(), new UTF8Encoding(false));
        }
    }
}
