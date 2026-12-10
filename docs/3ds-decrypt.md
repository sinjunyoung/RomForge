# 3DS › 복호화

<p class="lead">암호화된 3DS·CCI·CIA를 복호화합니다. 이미 복호화된 파일이 섞여 있어도 알아서 건너뜁니다.</p>

<div class="spec">
<span>입력·출력 <b>3DS · CCI · CIA (형식 유지)</b></span>
<span class="key">키파일 <b>3DS 키파일</b></span>
</div>

<div class="shot"><img alt="3DS 복호화 화면" src="https://github.com/user-attachments/assets/b57e2c6a-bd4a-4dbd-b44c-d234dd5fb349"></div>

## 사용 순서

<div class="steps" markdown>

1. 파일이나 폴더를 목록에 끌어다 놓습니다. 자물쇠 아이콘으로 암호화 여부를 확인할 수 있습니다.
1. **시작**을 누릅니다.

</div>

## 결과

- 원본과 같은 폴더에 `원본이름_dec.확장자`로 만들어집니다.
- 이미 복호화된 파일은 로그에 남기고 건너뜁니다.
- `certs.bin`은 필요 없습니다.
- ZCCI는 대상이 아닙니다. 먼저 [변환](convert.md)에서 CCI로 풀어 주세요.
