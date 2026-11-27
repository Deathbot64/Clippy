using Clippy.Core.Enums;
using Clippy.Core.Interfaces;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Clippy.Core.Services
{
	/// <summary>
	/// <see cref="IChatService"/> backed by a self-hosted Ollama server, using Ollama's native
	/// <c>POST /api/chat</c> endpoint. Responses stream back as JSON Lines (one JSON object per line).
	/// </summary>
	public class OllamaChatService : IChatService
	{
		public const string DefaultEndpoint = "http://localhost:11434";
		public const string DefaultModel = "llama3.2";

		// HttpClient is designed to be shared. The timeout is infinite on purpose: the first request
		// after idle has to load the model into memory (can take a while) and a reply can stream for
		// minutes. Callers cancel through the CancellationToken instead.
		private static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };

		private readonly ISettingsService settings;
		private readonly IKeyService keys;
		private readonly SearxngSearchService search;

		public OllamaChatService(ISettingsService settings, IKeyService keys, SearxngSearchService search)
		{
			this.settings = settings;
			this.keys = keys;
			this.search = search;
		}

		/// <summary>Configured server address, falling back to the local default.</summary>
		public string Endpoint =>
			string.IsNullOrWhiteSpace(settings.OllamaEndpoint) ? DefaultEndpoint : settings.OllamaEndpoint.Trim();

		/// <summary>Configured model name, falling back to the default.</summary>
		public string Model =>
			string.IsNullOrWhiteSpace(settings.OllamaModel) ? DefaultModel : settings.OllamaModel.Trim();

		public async Task<string> SendChatAsync(IEnumerable<IMessage> Messages)
		{
			var sb = new StringBuilder();
			await foreach (var chunk in StreamChatAsync(Messages).ConfigureAwait(false))
				sb.Append(chunk);
			return sb.ToString();
		}

		public async IAsyncEnumerable<string> StreamChatAsync(
			IEnumerable<IMessage> Messages,
			[EnumeratorCancellation] CancellationToken cancellationToken = default)
		{
			// The view model appends an empty assistant placeholder before streaming starts;
			// Ollama should never see it, so anything blank is dropped.
			var chat = Messages
				.Where(m => !string.IsNullOrWhiteSpace(m.MessageText))
				.Select(m => new Dictionary<string, string> { ["role"] = ToOllamaRole(m.Role), ["content"] = m.MessageText })
				.ToList();

			// Optional web search: append fresh SearXNG results to the latest user message.
			// This only changes the request; the saved chat history keeps the original text.
			var lastUser = chat.FindLastIndex(m => m["role"] == "user");
			if (lastUser >= 0)
			{
				var searchContext = await BuildSearchContextAsync(chat[lastUser]["content"], cancellationToken).ConfigureAwait(false);
				if (searchContext != null)
					chat[lastUser]["content"] += searchContext;
			}

			var payload = JsonSerializer.Serialize(new { model = Model, stream = true, messages = chat });

			using var response = await PostAsync("api/chat", payload, cancellationToken).ConfigureAwait(false);

			// Cancelling disposes the response, which unblocks a read that is waiting on the network.
			using var registration = cancellationToken.Register(() => response.Dispose());

			using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
			using var reader = new StreamReader(stream, Encoding.UTF8);

			while (true)
			{
				var line = await ReadLineAsync(reader, cancellationToken).ConfigureAwait(false);
				if (line is null)
					yield break; // stream ended
				if (line.Length == 0)
					continue;

				var (text, done) = ParseChunk(line);
				if (!string.IsNullOrEmpty(text))
					yield return text;
				if (done)
					yield break;
			}
		}

		/// <summary>
		/// Names of the models installed on the server (<c>GET /api/tags</c>). Used by the settings
		/// window to test the connection.
		/// </summary>
		public async Task<IReadOnlyList<string>> ListModelsAsync(CancellationToken cancellationToken = default)
		{
			using var request = CreateRequest(HttpMethod.Get, "api/tags");
			using var response = await SendAsync(request, cancellationToken).ConfigureAwait(false);
			var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);

			var names = new List<string>();
			using var doc = JsonDocument.Parse(body);
			if (doc.RootElement.TryGetProperty("models", out var models) && models.ValueKind == JsonValueKind.Array)
			{
				foreach (var model in models.EnumerateArray())
				{
					if (model.TryGetProperty("name", out var name) && name.GetString() is { Length: > 0 } n)
						names.Add(n);
				}
			}
			return names;
		}

		/// <summary>True if <paramref name="installed"/> contains <paramref name="model"/> (untagged names mean ":latest").</summary>
		public static bool IsInstalled(IEnumerable<string> installed, string model) =>
			installed.Any(n =>
				string.Equals(n, model, StringComparison.OrdinalIgnoreCase) ||
				string.Equals(n, model + ":latest", StringComparison.OrdinalIgnoreCase));

		// ---------------------------------------------------------------------------------------

		private async Task<string?> BuildSearchContextAsync(string question, CancellationToken cancellationToken)
		{
			if (!search.IsEnabled)
				return null;

			var query = SearxngSearchService.ToQuery(question);
			if (query is null)
				return null;

			try
			{
				var results = await search.SearchAsync(query, cancellationToken).ConfigureAwait(false);
				return SearxngSearchService.FormatForPrompt(results);
			}
			catch (Exception) when (cancellationToken.IsCancellationRequested)
			{
				throw new TaskCanceledException();
			}
			catch (Exception e)
			{
				// A broken search must not break the chat. Tell the model, so it doesn't pretend it searched.
				return "\n\n---\n(A web search was attempted for this message but failed: " + e.Message +
					" Answer from your own knowledge and tell the user that live web results were unavailable.)";
			}
		}

		private static string ToOllamaRole(Role role) => role switch
		{
			Role.System => "system",
			Role.Assistant => "assistant",
			_ => "user",
		};

		private Uri BuildUri(string path)
		{
			var endpoint = Endpoint;
			// Allow "192.168.1.50:11434" without a scheme.
			if (!endpoint.Contains("://"))
				endpoint = "http://" + endpoint;
			// TrimEnd keeps reverse-proxy path prefixes working, e.g. https://host/ollama
			return new Uri(endpoint.TrimEnd('/') + "/" + path);
		}

		private HttpRequestMessage CreateRequest(HttpMethod method, string path)
		{
			var request = new HttpRequestMessage(method, BuildUri(path));

			// Optional: a bearer token for Ollama behind an authenticating reverse proxy.
			// Plain Ollama has no auth, so this is normally empty.
			var token = keys.GetKey();
			if (!string.IsNullOrWhiteSpace(token))
				request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());

			return request;
		}

		private async Task<HttpResponseMessage> PostAsync(string path, string json, CancellationToken cancellationToken)
		{
			using var request = CreateRequest(HttpMethod.Post, path);
			request.Content = new StringContent(json, Encoding.UTF8, "application/json");
			return await SendAsync(request, cancellationToken).ConfigureAwait(false);
		}

		/// <summary>Sends the request and turns connection/HTTP failures into readable exceptions.</summary>
		private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			HttpResponseMessage response;
			try
			{
				// ResponseHeadersRead: hand back as soon as headers arrive so tokens can be shown as they stream.
				response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
					.ConfigureAwait(false);
			}
			catch (HttpRequestException e)
			{
				throw new InvalidOperationException(
					$"I couldn't reach Ollama at {Endpoint}. Is the server running and reachable from this PC? ({e.Message})", e);
			}

			if (response.IsSuccessStatusCode)
				return response;

			var status = response.StatusCode;
			var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
			response.Dispose();
			throw new InvalidOperationException(DescribeFailure((int)status, body));
		}

		private string DescribeFailure(int status, string body)
		{
			string detail = body;
			try
			{
				using var doc = JsonDocument.Parse(body);
				if (doc.RootElement.TryGetProperty("error", out var err) && err.GetString() is { Length: > 0 } msg)
					detail = msg;
			}
			catch (JsonException) { /* not JSON (e.g. an HTML error page from a proxy) - use it as-is */ }

			if (detail.Length > 300)
				detail = detail.Substring(0, 300) + "…";

			var hint = status switch
			{
				401 or 403 => " (the server wants a bearer token - add one in Settings)",
				404 => $" (is the model \"{Model}\" installed? Try: ollama pull {Model})",
				_ => "",
			};
			return $"Ollama answered with HTTP {status}: {detail}{hint}";
		}

		// StreamReader.ReadLineAsync has no CancellationToken overload on netstandard2.1, so cancellation
		// arrives as the response being disposed underneath it. Translate that back into a cancellation,
		// which is what ClippyViewModel expects (it catches TaskCanceledException).
		private static async Task<string?> ReadLineAsync(StreamReader reader, CancellationToken cancellationToken)
		{
			try
			{
				return await reader.ReadLineAsync().ConfigureAwait(false);
			}
			catch (Exception) when (cancellationToken.IsCancellationRequested)
			{
				throw new TaskCanceledException();
			}
		}

		/// <summary>
		/// Reads one JSON line of the stream, e.g.
		/// <c>{"message":{"role":"assistant","content":"Hel"},"done":false}</c>.
		/// "thinking" tokens from reasoning models arrive in a separate field and are ignored.
		/// </summary>
		private static (string? Text, bool Done) ParseChunk(string line)
		{
			using var doc = JsonDocument.Parse(line);
			var root = doc.RootElement;

			// Errors can also arrive mid-stream as {"error": "..."}
			if (root.TryGetProperty("error", out var err))
				throw new InvalidOperationException(err.GetString() ?? "Unknown Ollama error");

			string? text = null;
			if (root.TryGetProperty("message", out var message) &&
				message.ValueKind == JsonValueKind.Object &&
				message.TryGetProperty("content", out var content))
			{
				text = content.GetString();
			}

			var done = root.TryGetProperty("done", out var d) && d.ValueKind == JsonValueKind.True;
			return (text, done);
		}
	}
}
