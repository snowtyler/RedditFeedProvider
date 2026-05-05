using System;
using System.Runtime.InteropServices;

namespace RedditFeedProvider
{
    [ComImport]
    [Guid("00000001-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IClassFactory
    {
        void CreateInstance([MarshalAs(UnmanagedType.Interface)] object pUnkOuter, ref Guid riid, out IntPtr ppvObject);
        void LockServer(bool fLock);
    }

    public class ClassFactory<T> : IClassFactory where T : new()
    {
        public void CreateInstance(object pUnkOuter, ref Guid riid, out IntPtr ppvObject)
        {
            if (pUnkOuter != null)
            {
                // CLASS_E_NOAGGREGATION
                throw new COMException("No aggregation", unchecked((int)0x80040110)); 
            }

            object instance = new T();
            IntPtr pUnk = Marshal.GetIUnknownForObject(instance);
            
            try
            {
                Marshal.QueryInterface(pUnk, ref riid, out ppvObject);
            }
            finally
            {
                Marshal.Release(pUnk);
            }
        }

        public void LockServer(bool fLock)
        {
            // LockServer is generally ignored for out-of-proc servers in modern WinRT/AppContainer contexts, 
            // but can be implemented using reference counting if manual lifetime management is strictly needed.
        }
    }

    public static class ComRegistration
    {
        [DllImport("ole32.dll")]
        public static extern int CoRegisterClassObject(
            ref Guid rclsid, 
            [MarshalAs(UnmanagedType.Interface)] object pUnk, 
            int dwClsContext, 
            int flags, 
            out int lpdwRegister);

        [DllImport("ole32.dll")]
        public static extern int CoRevokeClassObject(int dwRegister);

        public const int CLSCTX_LOCAL_SERVER = 4;
        public const int REGCLS_MULTIPLEUSE = 1;
    }
}
