# 내 폴더에 묻기 (Ask the Folder)

> ⚠️ **이 저장소는 학습·이해를 돕기 위한 샘플 코드입니다. 프로덕션 사용을 목적으로 작성되지 않았습니다.**
>
> 개념 시연에 집중하기 위해 다음 사항이 의도적으로 빠져 있거나 단순화되어 있습니다 — 인증·인가, 요청 검증, 속도 제한, 동시성 제어, 비밀 관리, 에러 처리, 로깅·관측, 입력/응답 크기 제한, CSRF·XSS 방어, 의존성 핀, 테스트 등. 실제 서비스로 배포할 계획이라면 위 항목을 직접 보강해야 하며, 이 코드를 그대로 사용해 발생하는 문제에 대해서는 어떠한 보장도 제공되지 않습니다.

폴더 안의 **PDF, Markdown, 텍스트** 파일을 통째로 Gemini에 넘기고, **자연어 질문**을 던지면 모든 문서를 근거로 한국어 답변을 받는 작은 도구다. 답변 마지막 줄에는 어떤 파일을 근거로 삼았는지가 `[근거: 파일명1, 파일명2]` 형식으로 표기된다.

같은 비즈니스 로직을 두 가지 형태로 구현해 두었다.

- [`ask.py`](ask.py) — **Python 명령줄 CLI**. 혼자서 터미널로 빠르게 묻고 답을 받는다.
- [`ask.cs`](ask.cs) — **C# Web API + 브라우저 폼**. 한 번 띄워 두면 여러 사람이 브라우저나 HTTP로 호출한다.

두 스크립트는 같은 [`config.ini`](config.ini)를 읽으므로, 분석 대상 폴더나 모델을 한 번 설정하면 양쪽에 동시에 반영된다.

---

## 동작 방식

핵심은 **문서 파싱 단계가 없다**는 점이다. PDF 텍스트 추출, 표·이미지 처리, 청크 분할, 임베딩, 벡터 검색 같은 전통적인 RAG 파이프라인이 전부 사라진다. Gemini가 멀티모달 입력으로 PDF를 직접 이해하기 때문이다. 결과적으로 라이브러리 의존성이 줄어드는 것은 부차적이고, **유지보수 부담이 줄어드는 것**이 본질이다.

대신 다음을 전제로 한다.

- **지원 확장자는 `.pdf`, `.md`, `.txt` 셋**. Google Docs/Sheets/Slides 및 DOCX는 Drive 웹 UI의 *파일 → 다운로드 → PDF*로 미리 변환해 둔다. 이 결정 덕분에 PDF 파싱 라이브러리를 추가할 필요가 없다.
- 모든 파일을 **한 번의 요청에 함께 전송**한다. 따라서 폴더가 너무 크면 응답이 거부될 수 있다 (권장: 5–7개 / 총 10MB 이하).

---

## `ask.py` 와 `ask.cs` 의 차이

| 항목 | `ask.py` | `ask.cs` |
| --- | --- | --- |
| **형태** | 명령줄 CLI | Web API + 브라우저 폼 |
| **외부 의존성** | `google-genai` 한 개 | **0개** (`HttpClient` + REST 직접 호출) |
| **인증** | `GEMINI_API_KEY` 환경 변수 | `GEMINI_API_KEY` 환경 변수 |
| **설정** | [`config.ini`](config.ini) 공유 | [`config.ini`](config.ini) 공유 |
| **파일 업로드 시점** | 매 실행 시 (1인 도구 가정) | 서버 시작 시 1회 (다회 호출 가정) |
| **파일 전달 방식** | Gemini File API 업로드 | `inline_data`로 base64 임베드 |
| **인터페이스** | 표준 출력 | `POST /ask` (JSON) + `GET /`, `GET /ask` (HTML 폼) |
| **체감 응답 시간** | 3–5초 (업로드 + 생성) | 1–2초 (생성만, 부팅 후) |

두 구현은 단순히 언어가 다른 것이 아니라 **사용 패턴이 다르다**. 1인용 CLI는 호출 간에 상태가 없으므로 매번 업로드한다. 서버는 부팅 시 한 번 비용을 치르고 그 이후 모든 호출에서 그 비용을 분할 상환한다. 같은 코드를 *어떻게 배포하느냐*만 바꿔도 자연스럽게 따라온다.

---

## 사전 준비 (1회만, 약 5분)

### 1. Google AI Studio에서 API 키 발급

[Google AI Studio](https://aistudio.google.com/app/apikey)에서 키를 발급해 환경 변수에 저장한다.

```bash
# macOS / Linux
export GEMINI_API_KEY="<your-key>"
```

```powershell
# Windows (PowerShell)
$env:GEMINI_API_KEY = "<your-key>"
```

영구 저장하려면 셸 프로파일(`~/.zshrc`, `~/.bashrc`)이나 PowerShell 프로파일(`$PROFILE`)에 추가한다.

### 2. Google Drive Desktop 설치 (선택)

회사 문서를 로컬에서 직접 접근하려면 Drive Desktop이 가장 깔끔하다. 설치 후 동기화가 끝나면 일반 폴더처럼 보인다. 분석 대상 문서를 한 폴더에 모은 뒤 `config.ini` 의 `docs_dir` 을 그 경로로 지정한다.

| 플랫폼 | 일반적인 경로 |
| --- | --- |
| macOS | `~/Library/CloudStorage/GoogleDrive-<email>/내 드라이브/<폴더>` |
| Windows | `G:\내 드라이브\<폴더>` 또는 `C:\Users\<user>\Google Drive\내 드라이브\<폴더>` |

### 3. 분석 대상 문서 준비

- Google Docs/Sheets/Slides → 웹 UI에서 *파일 → 다운로드 → **PDF(.pdf)*** 로 저장
- DOCX 가 이미 있다면 Drive 에 업로드 후 같은 방법으로 PDF 로 변환
- 처음부터 `.md`/`.txt` 로 작성한 메모는 그대로 사용 가능

파일 수와 총 크기는 작게 유지하는 것이 좋다. base64 로 인코딩되어 메모리에 적재되며, 그대로 한 번에 Gemini 로 전송되므로 너무 많거나 큰 파일은 시작 시간과 응답 시간을 모두 늘린다.

### 4. 런타임 설치

```bash
# Python (uv, 최초 1회)
curl -LsSf https://astral.sh/uv/install.sh | sh
```

```powershell
# Windows (uv)
powershell -ExecutionPolicy ByPass -c "irm https://astral.sh/uv/install.ps1 | iex"
```

```bash
# .NET 10 SDK — file-based apps + AppContext.GetData 지원에 필수
dotnet --version    # 10.0.x 이상 확인
```

`uv` 덕분에 Python 은 가상 환경 활성화나 `pip install` 단계가 없다. 스크립트 헤더에 적힌 의존성을 자동으로 격리된 환경에 캐시한다. `.NET 10` 은 `dotnet run ask.cs` 한 줄로 csproj 없이 단일 `.cs` 파일을 실행할 수 있게 해 주는 핵심 기능을 제공한다.

### 5. `config.ini` 편집

스크립트와 같은 위치의 `config.ini` 에서 `docs_dir` 을 본인 환경에 맞게 수정한다. 모델과 확장자는 기본값을 권장한다.

```ini
[ask]
# 분석 대상 폴더 (절대 경로)
docs_dir   = /path/to/your/docs

# Gemini 모델
model      = gemini-2.5-flash

# 분석 대상 확장자 (쉼표 구분)
extensions = .pdf, .md, .txt
```

두 스크립트가 같은 파일을 읽으므로 **한 곳만 고치면 양쪽이 동시에 갱신**된다.

> ⚠️ `extensions` 에 `.docx` 등 새로운 확장자를 추가하면, [`ask.cs`](ask.cs) 의 `GetMimeType` 매핑도 함께 갱신해야 한다. 매핑되지 않은 확장자는 `application/octet-stream` 으로 전송되어 Gemini 가 거부할 수 있다.

---

## 실행

### Python CLI — `ask.py`

```bash
python ask.py "지난 분기 매출에서 가장 큰 이슈는 뭐였어?"
```

또는 `uv` 스크립트 모드로 직접 호출 (실행 권한이 있다면):

```bash
./ask.py "제품 기획 v3에서 v2 대비 바뀐 핵심은?"
```

첫 호출에서 의존성 다운로드 약 30초 + 파일 업로드 2–3초 + 답변 2–3초가 걸린다. 두 번째 호출부터는 의존성이 캐시되어 업로드 + 답변만 소요된다.

### C# Web API + 브라우저 폼 — `ask.cs`

```bash
dotnet run ask.cs
```

서버가 뜨면(첫 실행은 약 1분, 이후 즉시) 두 가지 방법으로 사용할 수 있다.

#### 방법 A — 브라우저

브라우저에서 `http://localhost:5000` 을 연다. 한 줄 질문을 입력하면 같은 페이지에 답변이 표시되고, 두 번째 질문부터는 1–2초 안에 답이 돌아온다. 폼 위에는 현재 서버가 로드한 파일 목록이 표시된다.

#### 방법 B — JSON API

```bash
curl -X POST http://localhost:5000/ask \
  -H "Content-Type: application/json" \
  -d '{"Question":"지난 분기 매출에서 가장 큰 이슈는 뭐였어?"}'
```

응답:

```json
{"answer":"...[근거: 파일1.pdf, 파일3.md]"}
```

---

## 설정 파일 `config.ini`

`[ask]` 섹션의 세 키를 사용한다.

| 키 | 설명 | 권장값/예시 |
| --- | --- | --- |
| `docs_dir` | 분석 대상 폴더의 절대 경로. `~` 로 시작하면 사용자 홈으로 확장된다. | `/Users/me/Drive/회의록` |
| `model` | 호출할 Gemini 모델 이름. 멀티모달을 지원해야 한다. | `gemini-2.5-flash` |
| `extensions` | 폴더에서 골라낼 확장자 목록 (쉼표 구분, 대소문자 무관). | `.pdf, .md, .txt` |

주석은 `#` 또는 `;` 로 시작한다. 세 키 외의 값은 무시된다.

---

## 자주 마주치는 문제 (Troubleshooting)

| 증상 | 원인 후보 | 조치 |
| --- | --- | --- |
| `GEMINI_API_KEY 환경 변수가 필요합니다` | 환경 변수가 현재 셸에 없음 | 새 셸을 열거나 셸 프로파일을 다시 `source` |
| `처리 가능한 문서가 없습니다` | `docs_dir` 경로 오타, 확장자 불일치 | `config.ini` 의 절대 경로와 `extensions` 목록 확인 |
| 첫 호출이 30초 이상 멈춤 | `uv` 의존성 캐시 빌드 / .NET SDK 초기화 | 정상. 두 번째 호출부터는 즉시 응답 |
| 브라우저에서 *Unable to connect* | macOS AirPlay 가 포트 5000 점유 | *시스템 설정 → 일반 → AirDrop과 핸드오프 → AirPlay 수신기* OFF, 또는 포트 변경 |
| HTTP 400 (`inline_data too large`) | base64 누적 크기 초과 | 폴더 내 파일 수/크기 축소 |
| HTTP 401 / 403 | API 키 무효·만료·할당량 초과 | Google AI Studio 에서 키 재발급, 할당량 확인 |
| 한 확장자만 답변에 등장하지 않음 | `GetMimeType` 매핑 누락 | [`ask.cs`](ask.cs) 의 `GetMimeType` 에 MIME 추가 |

---

## 알려진 제약 사항

1. **`Cadenza.Web` 의 `Get(string, Delegate)` 자동 query 바인딩** — `Get("/ask", (string? question) => ...)` 형태는 ASP.NET Minimal API 의 자동 query string 바인딩 패턴을 가정한다. 만약 GET 호출에서 `question` 이 항상 null 로 들어오면 `HttpContext` 직접 접근으로 바꿔야 한다.
2. **`AppContext.GetData("EntryPointFileDirectoryPath")`** — .NET 10 file-based apps 에서 스크립트 파일 위치를 알려주는 API다. SDK 버전 등에 따라 결과가 null 일 가능성이 있으므로, 운영 환경에서는 null 체크를 추가해 두는 것이 안전하다.
3. **Gemini API `inline_data` 누적 크기 한도** — 모든 파일을 한 번에 base64 로 인코딩해 보내므로 폴더가 크면 요청이 거부될 수 있다. 5–7개 / 총 10MB 이하를 권장한다. 더 큰 폴더가 필요하면 [`ask.py`](ask.py) 처럼 File API 업로드 방식으로 전환하는 것이 안전하다.
4. **확장자 추가 시 MIME 매핑 동기화** — `config.ini` 의 `extensions` 에 항목을 추가하면 [`ask.cs`](ask.cs) 의 `GetMimeType` 매핑도 함께 갱신해야 한다.

---

## 파일 구조

```text
ask/
├── ask.py        # Python CLI (uv 스크립트)
├── ask.cs        # C# Web API + 브라우저 폼 (.NET 10 file-based app)
├── config.ini    # 두 스크립트가 공유하는 설정
└── readme.md     # 이 문서
```
