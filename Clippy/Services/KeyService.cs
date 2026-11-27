using Clippy.Core.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Linq;
using Windows.Security.Credentials;

namespace Clippy.Services
{
    public class KeyService : IKeyService
    {
        // Optional bearer token for an Ollama server behind an authenticating reverse proxy.
        // Deliberately a different vault entry than the original app's OpenAI key.
        private const string Name = "Token";
        private const string Resource = "OllamaBearerToken";
        private PasswordVault Vault = new PasswordVault();

        public string GetKey()
        {
            try
            {
                return Vault.Retrieve(Resource, Name).Password;
            }
            catch
            {
                return "";
            }
        }

        public void SetKey(string key)
        {
            try { Vault.Remove(Vault.Retrieve(Resource, Name)); }
            catch { /* nothing stored yet */ }

            if (!string.IsNullOrEmpty(key))
                Vault.Add(new PasswordCredential(Resource, Name, key));
        }
    }
}
