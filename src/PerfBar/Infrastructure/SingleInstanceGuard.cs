using System;
using System.Security.Principal;
using System.Threading;

namespace PerfBar.Infrastructure
{
    internal sealed class SingleInstanceGuard : IDisposable
    {
        private readonly Mutex mutex;
        private bool ownsMutex;

        private SingleInstanceGuard(Mutex mutex, bool ownsMutex)
        {
            this.mutex = mutex;
            this.ownsMutex = ownsMutex;
        }

        public static SingleInstanceGuard TryAcquire()
        {
            string sid = WindowsIdentity.GetCurrent().User == null
                ? Environment.UserName
                : WindowsIdentity.GetCurrent().User.Value;
            string name = "Local\\PerfBar_" + sid.Replace('-', '_');
            bool createdNew;
            var mutex = new Mutex(true, name, out createdNew);
            return new SingleInstanceGuard(mutex, createdNew);
        }

        public bool IsOwner
        {
            get { return ownsMutex; }
        }

        public void Dispose()
        {
            if (ownsMutex)
            {
                try
                {
                    mutex.ReleaseMutex();
                }
                catch (ApplicationException)
                {
                }

                ownsMutex = false;
            }

            mutex.Dispose();
        }
    }
}

