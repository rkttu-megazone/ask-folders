#!/usr/bin/env dotnet run
#:sdk Cadenza.Web@1.0.7

using System.Net;
using System.Text.Json;

// 1. 설정 읽기
var scriptFileDirPath = AppContext.GetData("EntryPointFileDirectoryPath") as string;
var cfg = ParseIni(Path.Combine(scriptFileDirPath!, "config.ini"));
var docsDir = ExpandPath(cfg["ask.docs_dir"]);
var modelName = cfg["ask.model"];
var exts = cfg["ask.extensions"].Split(',')
    .Select(e => e.Trim().ToLowerInvariant())
    .ToHashSet();

var apiKey = Environment.GetEnvironmentVariable("GEMINI_API_KEY")
    ?? throw new InvalidOperationException("GEMINI_API_KEY 환경 변수가 필요합니다.");

// 2. 시작 시 폴더의 모든 문서를 base64 inline_data로 변환해 메모리에 보관
var docs = Directory.GetFiles(docsDir)
    .Where(p => exts.Contains(Path.GetExtension(p).ToLowerInvariant()))
    .OrderBy(p => p)
    .ToList();
WriteLine($"[{docs.Count}개 문서 로드 중...]");

var fileParts = new List<object>();
foreach (var path in docs)
{
    var bytes = await File.ReadAllBytesAsync(path);
    var mime = GetMimeType(path);
    fileParts.Add(new Dictionary<string, object>
    {
        ["inline_data"] = new Dictionary<string, string>
        {
            ["mime_type"] = mime,
            ["data"] = Convert.ToBase64String(bytes),
        }
    });
    WriteLine($"  + {Path.GetFileName(path)} ({mime}, {bytes.Length / 1024.0:F1} KB)");
}
WriteLine($"[준비 완료. 브라우저: GET /  |  API: POST /ask  |  로드된 파일: {fileParts.Count}개]");

// 3. HttpClient
var http = new HttpClient();
var url = $"https://generativelanguage.googleapis.com/v1beta/models/{modelName}:generateContent?key={apiKey}";

// --- 공유 비즈니스 로직 ---
async Task<string?> AskGeminiAsync(string question)
{
    var fileNames = string.Join(", ", docs.Select(Path.GetFileName));
    var prompt = "다음 첨부 자료를 근거로 한국어로 답하라. " +
                 $"첨부된 파일은 순서대로 다음과 같다: {fileNames}\n" +
                 "답변 마지막 줄에 '[근거: 파일명1, 파일명2]' 형식으로 사용한 파일명을 표시하라.\n\n" +
                 $"질문: {question}";

    var parts = new List<object>(fileParts);
    parts.Add(new Dictionary<string, string> { ["text"] = prompt });

    var body = new { contents = new[] { new { parts = parts.ToArray() } } };
    var response = await http.PostAsJsonAsync(url, body);
    response.EnsureSuccessStatusCode();

    using var json = await response.Content.ReadFromJsonAsync<JsonDocument>();
    return json!.RootElement
        .GetProperty("candidates")[0]
        .GetProperty("content")
        .GetProperty("parts")[0]
        .GetProperty("text")
        .GetString();
}

// 4. POST /ask — JSON API (curl, MCP, 다른 서비스에서 호출용)
Post("/ask", async (AskRequest req) =>
{
    var answer = await AskGeminiAsync(req.Question);
    return Results.Ok(new { answer });
});

// 5. GET / 또는 GET /ask — 브라우저용 폼+결과 페이지
Get("/", async (string? question) =>
    Results.Text(await RenderPageAsync(question), "text/html; charset=utf-8"));
Get("/ask", async (string? question) =>
    Results.Text(await RenderPageAsync(question), "text/html; charset=utf-8"));

async Task<string> RenderPageAsync(string? question)
{
    var fileNames = string.Join(", ", docs.Select(Path.GetFileName));
    var answerBlock = "";
    if (!string.IsNullOrWhiteSpace(question))
    {
        var answer = await AskGeminiAsync(question);
        answerBlock = $$"""
            <p class="q"><strong>질문:</strong> {{WebUtility.HtmlEncode(question)}}</p>
            <div class="a">{{WebUtility.HtmlEncode(answer)}}</div>
            """;
    }
    return $$"""
        <!DOCTYPE html>
        <html lang="ko">
        <head>
          <meta charset="utf-8">
          <title>내 폴더에 묻기</title>
          <style>
            body {
              font-family: -apple-system, BlinkMacSystemFont, "Segoe UI",
                           "Apple SD Gothic Neo", "Malgun Gothic", sans-serif;
              max-width: 760px; margin: 48px auto; padding: 0 24px;
              line-height: 1.65; color: #222;
            }
            h1 { font-size: 26px; margin-bottom: 6px; }
            .sources { color: #888; font-size: 13px; margin-bottom: 28px; }
            form { display: flex; gap: 8px; margin-bottom: 32px; }
            input[type=text] {
              flex: 1; padding: 12px 14px; font-size: 16px;
              border: 1px solid #d0d0d0; border-radius: 6px;
            }
            input[type=text]:focus { outline: none; border-color: #1a73e8; }
            button {
              padding: 12px 24px; font-size: 16px; border: none;
              background: #1a73e8; color: white; border-radius: 6px; cursor: pointer;
            }
            button:hover { background: #1557b0; }
            .q { color: #555; margin-bottom: 14px; font-size: 15px; }
            .a {
              white-space: pre-wrap; padding: 18px 20px;
              background: #f6f8fa; border-radius: 6px;
              border-left: 3px solid #1a73e8; font-size: 15px;
            }
          </style>
        </head>
        <body>
          <h1>내 폴더에 묻기</h1>
          <p class="sources">로드된 자료: {{WebUtility.HtmlEncode(fileNames)}}</p>
          <form method="get" action="/ask">
            <input type="text" name="question"
                   value="{{WebUtility.HtmlEncode(question ?? "")}}"
                   placeholder="예: 지난 분기 매출 이슈는 뭐였어?"
                   autofocus required>
            <button type="submit">묻기</button>
          </form>
          {{answerBlock}}
        </body>
        </html>
        """;
}

await Run();

// --- 헬퍼 ---
static Dictionary<string, string> ParseIni(string path)
{
    var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    string? section = null;
    foreach (var raw in File.ReadAllLines(path, System.Text.Encoding.UTF8))
    {
        var line = raw.Trim();
        if (line.Length == 0 || line.StartsWith('#') || line.StartsWith(';')) continue;
        if (line.StartsWith('[') && line.EndsWith(']'))
        {
            section = line[1..^1].Trim();
            continue;
        }
        var eq = line.IndexOf('=');
        if (eq < 0) continue;
        result[$"{section}.{line[..eq].Trim()}"] = line[(eq + 1)..].Trim();
    }
    return result;
}

static string ExpandPath(string p) => p.StartsWith("~")
    ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), p[2..])
    : p;

static string GetMimeType(string path) => Path.GetExtension(path).ToLowerInvariant() switch
{
    ".pdf" => "application/pdf",
    ".md" => "text/markdown",
    ".txt" => "text/plain",
    _ => "application/octet-stream",
};

record AskRequest(string Question);