using System.Runtime.InteropServices;

namespace WinAppDiet.Core.Files;

public sealed class WindowsRecycleBin : IRecycleBin
{
    private const uint Silent = 0x4, NoConfirmation = 0x10, NoConfirmMkDir = 0x200, NoErrorUi = 0x400, WantNukeWarning = 0x4000;
    private const uint RecycleOnDelete = 0x80000, EarlyFailure = 0x100000;
    private const int Abort = unchecked((int)0x80004004);
    private const int AccessDenied = unchecked((int)0x80070005);
    private const int RequiresElevation = unchecked((int)0x80270002);
    private const int AccessDeniedSource = unchecked((int)0x80270021);

    public void Send(string path)
    {
        if (!Path.Exists(path))
        {
            throw new FileNotFoundException("Nothing to recycle.", path);
        }

        // IFileOperation은 STA에서만 안정적으로 동작한다.
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                Recycle(path);
            }
            catch (Exception e)
            {
                error = e;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (error is not null)
        {
            throw error is IOException or UnauthorizedAccessException ? error : new IOException(error.Message, error);
        }
    }

    private static void Recycle(string path)
    {
        var itemId = typeof(IShellItem).GUID;
        SHCreateItemFromParsingName(path, 0, itemId, out var item);
        var operation = (IFileOperation)new FileOperation();
        var sink = new Sink();
        operation.SetOperationFlags(
            Silent | NoConfirmation | NoConfirmMkDir | NoErrorUi | WantNukeWarning | RecycleOnDelete | EarlyFailure);
        operation.DeleteItem(item, sink);
        var result = operation.PerformOperations();
        operation.GetAnyOperationsAborted(out var aborted);

        if (sink.DeletedPermanently)
        {
            throw new PermanentlyDeletedException($"Windows deleted this without using the recycle bin: {path}");
        }

        var failure = sink.Failure < 0 ? sink.Failure : result;
        if (failure is AccessDenied or RequiresElevation or AccessDeniedSource)
        {
            throw new UnauthorizedAccessException($"Access denied: {path}");
        }

        if (sink.WouldDeletePermanently)
        {
            throw new IOException("The recycle bin cannot hold this item.");
        }

        if (failure < 0 || aborted || Path.Exists(path))
        {
            throw new IOException($"Could not move to the recycle bin (0x{failure:X8}).");
        }
    }

    internal sealed class Sink : IFileOperationProgressSink
    {
        private const uint DeleteRecycleIfPossible = 0x80;

        public int Failure { get; private set; }
        public bool WouldDeletePermanently { get; private set; }
        public bool DeletedPermanently { get; private set; }

        public int PreDeleteItem(uint flags, nint item)
        {
            if ((flags & DeleteRecycleIfPossible) != 0)
            {
                return 0;
            }

            WouldDeletePermanently = true;
            return Abort;
        }

        public int PostDeleteItem(uint flags, nint item, int result, nint created)
        {
            Failure = result < 0 ? result : Failure;
            // 휴지통에 들어갔으면 그곳에 새로 생긴 항목이 함께 온다.
            DeletedPermanently |= result >= 0 && created == 0;
            return 0;
        }

        public int StartOperations() => 0;
        public int FinishOperations(int result) => 0;
        public int PreRenameItem(uint flags, nint item, nint name) => 0;
        public int PostRenameItem(uint flags, nint item, nint name, int result, nint created) => 0;
        public int PreMoveItem(uint flags, nint item, nint folder, nint name) => 0;
        public int PostMoveItem(uint flags, nint item, nint folder, nint name, int result, nint created) => 0;
        public int PreCopyItem(uint flags, nint item, nint folder, nint name) => 0;
        public int PostCopyItem(uint flags, nint item, nint folder, nint name, int result, nint created) => 0;
        public int PreNewItem(uint flags, nint folder, nint name) => 0;
        public int PostNewItem(uint flags, nint folder, nint name, nint template, uint attributes, int result, nint item) => 0;
        public int UpdateProgress(uint total, uint done) => 0;
        public int ResetTimer() => 0;
        public int PauseTimer() => 0;
        public int ResumeTimer() => 0;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void SHCreateItemFromParsingName(
        string path, nint context, in Guid id, [MarshalAs(UnmanagedType.Interface)] out IShellItem item);

    [ComImport, Guid("3AD05575-8857-4850-9277-11B85BDB8E09")]
    private class FileOperation;

    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem;

    // vtable 순서를 맞춰야 하므로 쓰지 않는 메서드도 선언한다.
    [ComImport, Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileOperation
    {
        void Advise(nint sink, out uint cookie);
        void Unadvise(uint cookie);
        void SetOperationFlags(uint flags);
        void SetProgressMessage(nint message);
        void SetProgressDialog(nint dialog);
        void SetProperties(nint properties);
        void SetOwnerWindow(nint owner);
        void ApplyPropertiesToItem(nint item);
        void ApplyPropertiesToItems(nint items);
        void RenameItem(nint item, nint name, nint sink);
        void RenameItems(nint items, nint name);
        void MoveItem(nint item, nint folder, nint name, nint sink);
        void MoveItems(nint items, nint folder);
        void CopyItem(nint item, nint folder, nint name, nint sink);
        void CopyItems(nint items, nint folder);
        void DeleteItem(IShellItem item, IFileOperationProgressSink sink);
        void DeleteItems(nint items);
        void NewItem(nint folder, uint attributes, nint name, nint template, nint sink);
        [PreserveSig] int PerformOperations();
        void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool aborted);
    }

    [ComImport, Guid("04B0F1A7-9490-44BC-96E1-4296A31252E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IFileOperationProgressSink
    {
        [PreserveSig] int StartOperations();
        [PreserveSig] int FinishOperations(int result);
        [PreserveSig] int PreRenameItem(uint flags, nint item, nint name);
        [PreserveSig] int PostRenameItem(uint flags, nint item, nint name, int result, nint created);
        [PreserveSig] int PreMoveItem(uint flags, nint item, nint folder, nint name);
        [PreserveSig] int PostMoveItem(uint flags, nint item, nint folder, nint name, int result, nint created);
        [PreserveSig] int PreCopyItem(uint flags, nint item, nint folder, nint name);
        [PreserveSig] int PostCopyItem(uint flags, nint item, nint folder, nint name, int result, nint created);
        [PreserveSig] int PreDeleteItem(uint flags, nint item);
        [PreserveSig] int PostDeleteItem(uint flags, nint item, int result, nint created);
        [PreserveSig] int PreNewItem(uint flags, nint folder, nint name);
        [PreserveSig] int PostNewItem(uint flags, nint folder, nint name, nint template, uint attributes, int result, nint item);
        [PreserveSig] int UpdateProgress(uint total, uint done);
        [PreserveSig] int ResetTimer();
        [PreserveSig] int PauseTimer();
        [PreserveSig] int ResumeTimer();
    }
}
