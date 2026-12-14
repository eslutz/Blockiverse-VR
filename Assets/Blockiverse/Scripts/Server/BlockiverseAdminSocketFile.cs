using System;
using System.IO;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace Blockiverse.Server
{
    // The operator controls the socket path. Never unlink a regular file, symlink, or another
    // running server's listener, even if the path is misconfigured. The world directory must
    // be writable only by its owner, just as it must be for saves and access lists.
    internal static class BlockiverseAdminSocketFile
    {
#if UNITY_STANDALONE_LINUX && !UNITY_EDITOR
        // Linux statx has a fixed, cross-architecture ABI. Request only type and inode and
        // do not follow the final symlink. The .NET Standard file APIs cannot identify sockets.
        const int CurrentDirectory = -100;
        const int NoFollow = 0x100;
        const uint TypeAndInode = 0x101;
        const ushort FileType = 0xf000;
        const ushort SocketFile = 0xc000;

        [StructLayout(LayoutKind.Explicit, Size = 256)]
        struct FileStatus
        {
            [FieldOffset(0)] public uint Mask;
            [FieldOffset(28)] public ushort Mode;
            [FieldOffset(32)] public ulong Inode;
        }

        [DllImport("libc", EntryPoint = "statx", SetLastError = true)]
        static extern int GetStatus(int dir, string path, int flags, uint fields, out FileStatus status);

        [DllImport("libc", EntryPoint = "chmod", SetLastError = true)]
        static extern int SetMode(string path, uint mode);

        static ulong GetSocketInode(string path)
        {
            if (GetStatus(CurrentDirectory, path, NoFollow, TypeAndInode, out FileStatus status) != 0 ||
                (status.Mask & TypeAndInode) != TypeAndInode || (status.Mode & FileType) != SocketFile)
                throw new IOException("The existing admin path is not a verified Unix socket.");
            return status.Inode;
        }
#endif

        public static void Prepare(string path)
        {
            if (!File.Exists(path))
                return;
#if UNITY_STANDALONE_LINUX && !UNITY_EDITOR
            ulong inode = GetSocketInode(path);
            using var probe = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            try
            {
                probe.Connect(new UnixDomainSocketEndPoint(path));
            }
            catch (SocketException error) when (error.SocketErrorCode == SocketError.ConnectionRefused)
            {
                RemoveOwned(path, inode);
                return;
            }
#endif
            throw new IOException("The admin path is already in use.");
        }

        public static ulong Secure(string path)
        {
#if UNITY_STANDALONE_LINUX && !UNITY_EDITOR
            ulong inode = GetSocketInode(path);
            if (SetMode(path, 0x180) != 0) // 0600
                throw new IOException("Could not restrict the admin socket to the server account.");
            return inode;
#else
            return 0;
#endif
        }

        public static void RemoveOwned(string path, ulong inode)
        {
#if UNITY_STANDALONE_LINUX && !UNITY_EDITOR
            if (inode != 0 && File.Exists(path) && GetSocketInode(path) == inode)
                File.Delete(path);
#endif
        }
    }
}
