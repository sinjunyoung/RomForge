# Wii U › 포맷 변환

<p class="lead">WUD·WUX 디스크 이미지, Cemu용 WUA, 실기용 WUP, Loadiine 폴더를 서로 바꿉니다.</p>

<div class="spec">
<span>입력·출력 <b>WUD · WUX · WUA · WUP · Loadiine</b></span>
<span class="key">키파일 <b>keys.txt (WUD·WUX만)</b></span>
</div>

<div class="shot"><img alt="Wii U 포맷 변환 화면" src="https://github.com/user-attachments/assets/aa581d61-a660-440b-994f-4d02b9e205d8"></div>

## 사용 순서

<div class="steps" markdown>

1. WUP·Loadiine 폴더나 WUD·WUX·WUA 파일을 목록에 끌어다 놓습니다.
1. 줄마다 **출력** 열에서 결과 형식을 고릅니다.
1. **출력 폴더**를 정하고 **시작**을 누릅니다. 마지막에 쓴 폴더는 기억됩니다.

</div>

## 변환 조합

| 입력 | 출력 |
|---|---|
| WUP 폴더 | Loadiine, WUA |
| Loadiine 폴더 | WUP, WUA |
| WUD · WUX (디스크 이미지) | WUA, WUP, Loadiine |
| WUA (Cemu 아카이브) | WUP, Loadiine |

## 알아둘 점

- 게임 폴더가 아닌 일반 폴더를 놓으면 안을 뒤져 게임 폴더와 파일을 각각 추가합니다.
- WUA 하나에 본편·업데이트·DLC가 함께 들어 있으면 **타이틀마다 결과물이 하나씩** 나옵니다. 본편 + DLC 2개가 든 WUA를 WUP로 바꾸면 WUP 폴더 3개가 생깁니다.
- 결과 이름은 `타이틀명 [WUP]`, `타이틀명 [로딘]` 폴더 또는 `타이틀명.wua`입니다. 같은 이름이 있으면 새 이름으로 만듭니다.
