namespace EyeTrackerMouse;

internal sealed class SingleInstance : IDisposable
{
    private readonly Mutex mutex;
    private readonly bool ownsMutex;

    public bool Acquired => ownsMutex;

    public SingleInstance(string name)
    {
        mutex = new Mutex(false, name);
        try
        {
            try
            {
                ownsMutex = mutex.WaitOne(0);
            }
            catch (AbandonedMutexException)
            {
                ownsMutex = true;
            }
        }
        catch
        {
            mutex.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        if (ownsMutex) mutex.ReleaseMutex();
        mutex.Dispose();
    }
}
