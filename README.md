# 2D Combat Training Center

Unity 2D 액션 게임의 C# 게임플레이 스크립트 저장소입니다.

<img src="Images/ProjectCover.png" alt="2D Combat Training Center 타이틀 화면" width="440">

[게임 설계 문서](https://capable-shade-0e8.notion.site/2D-Combat-Training-Center-401f11a67c9c81659388e84c5944d0a3)

## 게임 루프

```mermaid
flowchart TD
    Save["세이브 슬롯 · 난이도"] --> Lobby["로비 · 훈련 준비"]
    Lobby --> Run["과정 선택 · 실습 / 던전"]
    Run -->|수료| Result["성적 기록 · 첫 수료 필증"]
    Result --> Unlock["다음 과정 · 로비 시설 개방"]
    Unlock --> Lobby
    Run -->|재도전| Run
    Run -->|중단| Lobby
```
