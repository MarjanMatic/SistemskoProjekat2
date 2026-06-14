using Projekat1;

RequestHandler.LoadToken();
RequestHandler.SetMaxConcurrentCount(8);
var server = new Server(["http://localhost:8081/"]);

new Thread(stopOnKeypress).Start();
server.Start();

void stopOnKeypress()
{
    Console.ReadKey(intercept: true);
    server.Stop();
}