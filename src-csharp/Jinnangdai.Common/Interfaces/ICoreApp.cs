using System;

namespace Jinnangdai.Common.Interfaces;

public interface ICoreApp
{
    string Version { get; }
    string Codename { get; }
    void Initialize(string baseDirectory, string[] args);
    void ConfigureSessionCache(Runtime.SessionCacheManager? sessionCache) { }
}
