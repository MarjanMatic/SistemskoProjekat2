using Projekat1;

var handler = new RequestHandler(10);
var server = new Server(["http://localhost:8081/"], handler);

var task = Task.Factory.StartNew(() => stopOnKeypress(), TaskCreationOptions.LongRunning);
server.Start();

void stopOnKeypress()
{
    Console.ReadKey(intercept: true);
    server.Stop();
}