#!/usr/bin/env -S uv run --script
# /// script
# requires-python = ">=3.12"
# dependencies = ["google-genai"]
# ///
"""내 폴더에 묻기 — Gemini 멀티모달로 문서 폴더에 자연어 질문"""
import sys
import configparser
from pathlib import Path
from google import genai

# 1. 설정 읽기 (스크립트와 같은 위치의 config.ini)
cfg = configparser.ConfigParser()
cfg.read(Path(__file__).parent / "config.ini", encoding="utf-8")
docs_dir = Path(cfg["ask"]["docs_dir"]).expanduser()
model_name = cfg["ask"]["model"]
exts = {e.strip().lower() for e in cfg["ask"]["extensions"].split(",")}

# 2. 질문 받기
if len(sys.argv) < 2:
    sys.exit("사용법: python ask.py \"질문\"")
question = sys.argv[1]

# 3. 폴더 내 문서를 Gemini File API에 업로드
client = genai.Client()
docs = sorted(p for p in docs_dir.iterdir() if p.suffix.lower() in exts)
if not docs:
    sys.exit(f"{docs_dir}에 처리 가능한 문서가 없습니다.")
print(f"[{len(docs)}개 문서 분석 중...]", file=sys.stderr)
uploaded = [client.files.upload(file=p) for p in docs]

# 4. 질문 + 모든 파일을 한 번의 호출로 전달
prompt = (
    "다음 자료를 근거로 한국어로 답하라. "
    "답변 마지막 줄에 '[근거: 파일명1, 파일명2]' 형식으로 출처를 표시하라.\n\n"
    f"질문: {question}"
)
response = client.models.generate_content(
    model=model_name,
    contents=[*uploaded, prompt],
)

# 5. 표준 출력
print()
print(response.text)