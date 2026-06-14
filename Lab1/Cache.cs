using Newtonsoft.Json.Linq;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Reflection.Metadata;
using System.Text;
using System.Threading.Tasks;

namespace Projekat1
{
    struct CacheEntry
    {
        public DateTimeOffset timestamp;
        public JObject json;
    }
    internal class Cache
    {

        private readonly ConcurrentDictionary<string, CacheEntry> cache;
        private const int CACHE_TIMELIMIT_SECONDS = 30;
        private CancellationTokenSource token;

        public Cache()
        {
            cache = new ConcurrentDictionary<string, CacheEntry>();
            token = new CancellationTokenSource();
            Task.Factory.StartNew(
                () => invalidator(token.Token),
                TaskCreationOptions.LongRunning
            );
        }

        public void Stop()
        {
            if (!token.IsCancellationRequested)
                token.Cancel();
        }

        private async void invalidator(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(CACHE_TIMELIMIT_SECONDS), token)
                    .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

                if (token.IsCancellationRequested)
                    break;

                foreach(KeyValuePair<string, CacheEntry> kvp in  cache)
                {
                    TimeSpan timeInCache = DateTimeOffset.UtcNow - kvp.Value.timestamp;
                    if (timeInCache.TotalSeconds >= CACHE_TIMELIMIT_SECONDS)
                    {
                        cache.TryRemove(kvp.Key, out _);
                        Console.WriteLine("Removed " + kvp.Key + " from cache");
                    }
                }
            }
            Console.WriteLine("Stopped cache invalidator");
        }

        public JObject? get(string key)
        {
            if (cache.TryGetValue(key, out CacheEntry entry))
            {
                TimeSpan timeInCache = DateTimeOffset.UtcNow - entry.timestamp;
                if (timeInCache.TotalSeconds < CACHE_TIMELIMIT_SECONDS)
                {
                    return entry.json;
                }
            }

            return null;
        }

        public void set(string key, JObject value)
        {
            CacheEntry newEntry = new CacheEntry();
            newEntry.timestamp = DateTimeOffset.UtcNow;
            newEntry.json = value;

            cache[key] = newEntry;
        }

    }
}
