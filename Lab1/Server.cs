using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Projekat1
{
    internal class Server
    {
        private readonly HttpListener listener;
        private readonly RequestHandler handler;
        private bool running;
        public Server(string[] prefixes, RequestHandler handler)
        {
            if (!HttpListener.IsSupported)
                throw new PlatformNotSupportedException("Http listener is not supported on this system");

            if (prefixes == null || prefixes.Length == 0)
                throw new ArgumentException("prefixes");

            listener = new HttpListener();
            foreach (string prefix in prefixes)
                listener.Prefixes.Add(prefix);

            this.handler = handler;
        }

        public async void Start() {
            if (listener.IsListening)
                throw new InvalidOperationException("Server has already been started");

            running = true;
            listener.Start();
            Console.WriteLine("Listening");

            while (running)
            {
                try
                {
                    HttpListenerContext context = listener.GetContext();
                    if (!running)
                    {
                        context.Response.Close();
                        break;
                    }
                    handler.Enqueue(context);
                }
                catch (Exception ex)
                {
                    if (!listener.IsListening)
                        break;

                    Console.WriteLine(ex.ToString());
                }
            }
            handler.StopAndWaitCompletion();
        }

        public void Stop()
        {
            Console.WriteLine("Stopping");
            running = false;
            handler.StopAndWaitCompletion();
            listener.Stop();
        }
    }
}
