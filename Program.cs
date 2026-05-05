using System;
using System.Threading;

namespace RedditFeedProvider
{
    public class Program
    {
        // COM Servers require the MTAThread attribute for the main entry point
        [MTAThread]
        public static void Main(string[] args)
        {
            // Provide the CLSID of your FeedProvider
            Guid clsid = typeof(FeedProviderImpl).GUID;
            var classFactory = new ClassFactory<FeedProviderImpl>();

            int hr = ComRegistration.CoRegisterClassObject(
                ref clsid,
                classFactory,
                ComRegistration.CLSCTX_LOCAL_SERVER,
                ComRegistration.REGCLS_MULTIPLEUSE,
                out int cookie);

            if (hr < 0)
            {
                // Handle registration failure, hr is the HRESULT
                return;
            }
            
            // Keep the out-of-process server alive. 
            // In a production scenario, we wait on an event that signals when the server 
            // has no more active instances or connections.
            Thread.Sleep(Timeout.Infinite);

            // Clean up when shutting down
            ComRegistration.CoRevokeClassObject(cookie);
        }
    }
}
