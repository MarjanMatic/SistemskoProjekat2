using Microsoft.Extensions.Configuration;
using Newtonsoft.Json.Linq;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;

namespace Projekat1
{

    internal class RequestHandler
    {
        private readonly HttpClient client;
        private string token;
        private string user;

        private readonly Cache cache;
        private readonly ConcurrentDictionary<string, object> lockCache;

        private readonly ConcurrentDictionary<int, Task> activeTasks;

        public RequestHandler(int concurrentLimit)
        {
            ThreadPool.SetMaxThreads(concurrentLimit, concurrentLimit);
            LoadToken();
            client = new HttpClient();
            cache = new Cache();
            lockCache = new ConcurrentDictionary<string, object>();
            activeTasks = new ConcurrentDictionary<int, Task>();
        }
        private void LoadToken()
        {
            IConfigurationRoot secrets = new ConfigurationBuilder()
                .AddUserSecrets<Program>()
                .Build();


            if (secrets["github_token"] == null)
                throw new Exception("You need to set github token");

            if (secrets["user-agent"] == null)
                throw new Exception("You need to set user-agent");

            token = secrets["github_token"];
            user = secrets["user-agent"];
        }
        public void StopAndWaitCompletion()
        {
            cache.Stop();
            Task.WaitAll(activeTasks.Values);
        }
        public void Enqueue(HttpListenerContext context)
        {
            var task = Task.Run(() => handleRequest(context));
            activeTasks.TryAdd(task.Id, task);
            task.ContinueWith(_ => activeTasks.TryRemove(task.Id, out _));
        }

        private void handleRequest(object? state)
        {
            if (state == null)
            {
                throw new ArgumentNullException("state");
            }

            var context = (HttpListenerContext)state;

            HttpListenerRequest request = context.Request;
            HttpListenerResponse response = context.Response;
            Console.WriteLine("Request " + request.QueryString["repo"]);

            if (!CheckRequest(request, response))
            {
                return;
            }

            string repo = request.QueryString["repo"];
            JObject data = cache.get(repo);
            if (data != null)
            {
                //Cache hit
                Console.WriteLine("Cache Hit on " + repo);
                Respond(response, HttpStatusCode.OK, data.ToString());
                return;
            }
            //Cache miss
            lock (lockCache.GetOrAdd(repo, new object()))
            {
                // Check again
                data = cache.get(repo);
                if (data != null)
                {
                    // Cache hit
                    Console.WriteLine("Cache hit on " + repo + " prevented stampede");
                    Respond(response, HttpStatusCode.OK, data.ToString());
                    return;
                }
                Console.WriteLine("Cache miss on " + repo);
                try
                {
                    JArray gitResponse = GithubRequest(repo);
                    int totalCommits = 0;
                    data = new JObject();
                    foreach (var commiter in gitResponse)
                    {
                        var author = (string)commiter["author"]["login"];
                        var commits = (int)commiter["total"];
                        totalCommits += commits;

                        data.Add(author, commits);
                    }
                    data.Add("total", totalCommits);

                    cache.set(repo, data);
                    Console.WriteLine("Updating cache " + repo);
                }
                catch (HttpRequestException e)
                {
                    if (e.StatusCode == HttpStatusCode.NotFound)
                    {
                        Respond(response, HttpStatusCode.NotFound, "Repo doesn't exist");
                        return;
                    }
                }
                catch (Exception e)
                {
                    Console.WriteLine(e.Message);
                    Respond(response, HttpStatusCode.InternalServerError);
                    return;
                }

            }

            Respond(response, HttpStatusCode.OK, data.ToString());
            return;
        }

        private JArray GithubRequest(string repo)
        {
            string url = "https://api.github.com/repos/" + repo + "/stats/contributors";
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            request.Headers.Add("User-Agent", user);
            request.Headers.Add("X-GitHub-Api-Version", "2026-03-10");

            Console.WriteLine("Sent request to github " + repo);
            Stopwatch sw = Stopwatch.StartNew();
            using var response = client.Send(request);
            sw.Stop();
            Console.WriteLine("Got response " + repo + " in " + sw.Elapsed.TotalSeconds + "s");
            response.EnsureSuccessStatusCode();

            string content = response.Content.ReadAsStringAsync().Result;
            if (content.Equals("{}"))
                return new JArray();

            JArray json = JArray.Parse(content);
            return json;
        }
        private bool CheckRequest(HttpListenerRequest request, HttpListenerResponse response)
        {
            if (!request.HttpMethod.Equals("GET"))
            {
                Respond(response, HttpStatusCode.BadRequest, "Invalid request");
                return false;
            }

            if (request.Url != null && !request.Url.AbsolutePath.Equals("/"))
            {
                Respond(response, HttpStatusCode.NotFound);
                return false;
            }

            string? repo = request.QueryString["repo"];
            if (request.QueryString.Count != 1 ||
                request.QueryString.GetKey(0) != "repo" ||
                string.IsNullOrWhiteSpace(repo))
            {
                Respond(response, HttpStatusCode.BadRequest, "Invalid arguments");
                return false;
            }

            if (!Regex.IsMatch(repo, ".+/.+"))
            {
                Respond(response, HttpStatusCode.BadRequest, "Repo should be in format owner/repo");
                return false;
            }

            return true;
        }

        private void Respond(HttpListenerResponse response, HttpStatusCode statusCode, string? msg = null)
        {
            response.StatusCode = (int)statusCode;
            Stream output = response.OutputStream;

            if (!string.IsNullOrWhiteSpace(msg))
            {
                byte[] buffer = System.Text.Encoding.UTF8.GetBytes(msg);
                response.ContentLength64 = buffer.Length;
                output.Write(buffer, 0, buffer.Length);
            }
            output.Close();
        }
    }
}
