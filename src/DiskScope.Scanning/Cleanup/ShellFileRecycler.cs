namespace DiskScope.Scanning.Cleanup;

/// <summary>
/// Windows'un kendi Geri Dönüşüm Kutusu işlemini kullanır (SHFileOperation, FOF_ALLOWUNDO).
/// FOF_WANTNUKEWARNING sayesinde dosya kutuya sığmıyor ve kalıcı silinecekse Windows kullanıcıya sorar;
/// kullanıcı vazgeçerse (Declined) işlem durdurulur. Sessizce kalıcı silme olmaz.
/// </summary>
public sealed class ShellFileRecycler : IFileRecycler
{
    public RecycleOutcome Recycle(string path)
    {
        if (!OperatingSystem.IsWindows() || string.IsNullOrWhiteSpace(path))
        {
            return RecycleOutcome.Failed;
        }

        try
        {
            var operation = new NativeMethods.ShFileOpStruct
            {
                Func = NativeMethods.FoDelete,

                // Liste çift sıfırla biter: bir tane burada, bir tane de marshaller ekler.
                From = path + "\0",
                Flags = (ushort)(NativeMethods.FofAllowUndo
                                 | NativeMethods.FofNoConfirmation
                                 | NativeMethods.FofNoErrorUi
                                 | NativeMethods.FofSilent
                                 | NativeMethods.FofWantNukeWarning)
            };

            var result = NativeMethods.ShFileOperation(ref operation);

            if (operation.AnyOperationsAborted)
            {
                return RecycleOutcome.Declined;
            }

            return result == 0 ? RecycleOutcome.Recycled : RecycleOutcome.Failed;
        }
        catch (Exception)
        {
            return RecycleOutcome.Failed;
        }
    }
}
