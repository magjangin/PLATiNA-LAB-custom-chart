# PLATiNA LAB-unity-il2cpp — 다음 단계 (미구현 / 인게임 확인 필요)

> `AGENTS.md`에서 2026-12-01에 분리한 원문입니다 (내용 무손실, 상대 링크만 `../../` 기준으로 보정). 허브: [AGENTS.md](../../AGENTS.md)

## 0. 새 빌드 `27621406` 이식 (2026-12-23 조사만 함, 미착수)

새 빌드의 인터롭을 게임을 켜지 않고 만들어 모드를 빌드해 본 결과다. 컴파일 오류 약 100개, 하네스는 패치 클래스의 특성에 적힌 타입을 못 찾아 중단된다. **게임에서 켜 본 것은 아니다.**

- **없어진 타입(다시 분석해야 함):** `Main.Catalog`의 `SongDataManager`·`SongListBuilder`, `Main.Catalog.Scheme.Song`의 `SongInfo`·`PatternInfo`·`SongMetaDataInfo`, `Main.Select.Category.CategoryCacheFactory`와 `Cache.*` 전부, `Main.Select.V2.SongSelectDataContext`, `Main.Select.DetailViewer.DetailViewerManager`, `Main.Result.SectionController`, `Main.InGame.Score.ScoreRecorder`. 곡 정보는 `Main.Catalog.Song`·`Main.Catalog.Pattern`(예전 `DataModel.Catalog.*`)으로 옮겨 간 것으로 보이지만 대응 관계는 확인하지 않았다.
- **이름공간만 옮겨진 타입(찾아 바꾸기 수준):** `Main.InGame.Pattern.{PatternParser, PatternData, NoteEntity, BarEntity, ShiftEntity, …}` → `Main.PatternData.*`, `Main.InGame.Pattern.Note.{AbstractNote, JudgeResult, LongNote, …}` → `Main.InGame.Note.*`, `JudgmentType`·`ClearType` → `Main.Record.*`, `Main.InGame.Score.GameEndResultSnapShot` → `Main.Record.Score.*`, `Main.InGame.Score.Schema.GameEndResult` → `Main.Record.Score.Schema.*`, `Main.InGame.Modifier.*` → `Main.PatternData.Modifier.*`.
- **영향 받는 파일:** `CustomSongPatches.cs`, `CustomSongs*.cs`, `CustomSongModel.cs`, `CustomCharts.cs`, `OfflineSession.cs`, `CurtainBypassPatches.cs`, `DiagnosticPatches.cs`, `PlayAssist.cs`, `PlayOverlay*.cs`. 차트 읽기·판정바·키뷰어 쪽은 이름공간만 바꾸면 될 가능성이 크고, 곡 목록 주입과 선곡 화면이 큰일이다.
- **게임을 켜지 않고 새 인터롭 만드는 법:** 게임의 `Cpp2IL.exe --game-path <게임> --exe-name "PLATiNA LAB" --output-as dummydll --use-processor attributeanalyzer,attributeinjector,callanalyzer --output-to <임시>` → `OneMoreMix-unity-il2cpp`의 `tools/InteropGen`(커밋 `3172467` 시점 소스, MelonLoader 0.7.3용. 이후 고친 것은 0.7.5용이라 빌드되지 않는다)으로 생성. 두 단계 합쳐 1분 남짓이다. 결과 폴더를 `-p:GameRoot=`와 `PLATINALAB_GAME`으로 넘기면 빌드와 하네스를 돌릴 수 있다.
- 옛 빌드로 계속 쓰려면 DepotDownloader로 `26909943`을 따로 받아야 한다.

## 7. 다음 단계 (미구현 / 인게임 확인 필요)
- 127차(v1.7.3) 인게임 확인: UTF-8 BOM(`EF BB BF`)으로 저장한 `chart.json`·`song_ids.json`·`song_ownership.json`이 정상 로드되는지, 커스텀 곡 결과 화면 로그(`SendGameEnd 서버 전송 생략, 로컬 결과 반환 (score=...)`)에 점수가 이전과 동일하게 찍히는지. 보류 확인: `UserData\PLATiNALAB\CustomCharts\*.json` 오버라이드 파일의 UTF-8 BOM을 게임 `PatternParser.Parse`가 자체 허용하는지 실측 후 필요 시 처리.
- 121~125차(v1.7.1) 묶음 인게임 확인: 아래 123·124차 항목에 더해, 122차 — 같은 채널에서 홀드(`HoldStart`/`HoldEnd` 또는 LNTYPE 1) 바로 뒤에 `#LNOBJ`가 오는 BMS가 홀드 앞 단노트를 늘리지 않는지, 121차 — `OfflineNickname`을 이모지 포함 32자 넘게 적었을 때 닉네임 끝이 깨진 글자(�) 없이 잘리는지. 125차는 하네스 전용 변경이라 실기 항목 없음.
- 124차 인게임 확인: `OfflineMode=1`로 켠 직후(로그인 우회 전) 타이틀에서 종료를 누르면 `Application.Quit() 차단 (오프라인 실행 유지): 로그인 완료 전이라 막습니다. … N초가 지나면 종료할 수 있습니다` 경고가 나오는지, 선곡 화면 진입 후 서버 오류 우회 직후 종료는 기존대로 `2초 뒤 다시 종료를 누르세요` 안내 + 두 번째 누름에서 종료되는지.
- 123차 인게임 확인: (재현 조건 드묾) `info.txt`에 난이도를 6개 이상 적어 일부 차트가 `… 게임에 없거나 중복 → '없음'` 경고를 받는 곡을 첫 번째 폴더로 두고 선곡 화면을 여러 번 오갔을 때, 같은 곡의 패턴이 중복으로 보이지 않는지(`[CustomSongs] 주입:` 로그가 진입마다 반복되지 않는지).
- 65차(v1.5.36): 다음 배포 때 `gh release view <태그> --json body`의 첫 바이트가 BOM(`EF BB BF`)이 아닌지 확인. 56~64차 인게임 확인 항목을 한 번의 플레이 세션으로 묶어 점검할 것 (커스텀 곡 1곡 완주 + OfflineMode=1 재시작 1회면 대부분 확인됨).
- 64차(v1.5.35) 인게임 확인: Windows-1252로 저장된 info.txt(예: `Café`)의 곡 제목이 깨지지 않는지, 기존 CP949·Shift-JIS 커스텀 곡 제목이 그대로인지.
- 63차(v1.5.34) 인게임 확인: 커스텀 곡을 끝까지 플레이한 뒤 `[Health] ... 핵심 훅 호출 정상`이 그대로 나오는지(ReportPlay 순서 변경), `[Ownership] 저장 점검 예외` 경고가 없는지.
- 62차(v1.5.33) 인게임 확인: (재현 어려움) `song_ownership.json`을 다른 프로그램으로 배타 잠금한 채 게임을 켜고 몇 초 뒤 잠금을 풀면 `[Ownership] 시작 때 잠겨 있던 소유 기록을 다시 읽어 합쳤습니다` 로그가 나오고 파일 항목 수가 줄지 않는지.
- 61차(v1.5.32) 인게임 확인: `OfflineMode=1` 첫 실행에서 여전히 `TitleDirector.LoadPrologueScene 스킵 -> MainMenu로 직행` 로그와 함께 메인 메뉴로 가는지(`MainMenu 직행 실패` 로그가 없어야 정상). 보류 조사: ISIL 덤프로 `StorySequenceDirector.AskTutorialAndProceed` 본문이 다음 씬 전환을 포함하는지.
- 60차(v1.5.31) 인게임 확인: 판정바 라벨이 정상 글꼴로 나오는지(백오프가 정상 환경에 영향 없음), 0.0ms 판정에 `(JUST)`가 표시되는지.
- 59차(v1.5.30) 인게임 확인: 커버 파일을 다른 프로그램으로 잠근 채 선곡 화면을 열면 `커버 파일 읽기 실패 ... 1초마다 다시 시도` 경고가 한 번만 나오고, 잠금을 풀면 커버가 나타나는지. 보류 조사: `Il2CppHighendGames.HEAudio.AudioFormat`에 Opus가 있는지 디컴파일로 확인.
- 58차(v1.5.29) 인게임 확인: BGA 레이어2(`0A`)나 지뢰(`D1~`) 채널이 있는 BMS에서 `[BMS] ... BGM 시작` 로그 위치가 음원 오브젝트 위치와 같고 노트·음악이 맞는지.
- 57차(v1.5.28) 인게임 확인: `config.txt`에 `Auto Play = 1`을 적으면 오토 플레이가 켜지는지(`알 수 없는 설정 키` 경고 없음), 선곡 화면을 두 번 들어갔을 때 `카테고리 목록` 로그가 첫 회만 나오는지.
- 56차(v1.5.27) 인게임 확인: `info.txt`에 `곡　제목 : 테스트`(전각 공백)처럼 적은 곡이 선곡 화면에 그 제목으로 나오는지.
- 55차(v1.5.26) 보류 조사: 이 게임의 ISIL 덤프가 아직 없다 (`modding-support-tool`의 마지막 덤프는 다른 게임). `ModdingSupportTool dump-isil "H:\steam\steamapps\common\PLATiNA LAB"`로 만든 뒤 `ErrorDialogCollection.APIServerError`·`ShowErrorForCode`가 `Application.Quit`로 이어지는지 확인하면, 51차의 "재요청 허용" 대신 `Offline.NoteBlockedError` 호출 대상을 치명 오류로만 좁힐 수 있다.
- 55차(v1.5.26) 인게임 확인: (배포 도구) 다음 `release.ps1 -Publish`에서 `에셋 확인: PLATiNALAB.Mod.dll N 바이트 일치`가 출력되는지.
- 54차(v1.5.25) 인게임 확인: BMS 하나(또는 `chart.json` 하나)를 easy·hard가 함께 쓰는 곡에서 난이도를 바꿔 플레이할 때 둘 다 `[CustomCharts] 커스텀 곡 BMS 적용` 로그가 한 번씩 나오고 BGM·BGA가 정상인지.
- 53차(v1.5.24) 인게임 확인: (실기 영향 작음) FAT32·네트워크 드라이브에 게임이 있을 때 `교체 저장(File.Replace) 불가` 경고가 실행당 한 번만 나오는지.
- 52차(v1.5.23) 인게임 확인: `config.txt`에 `AutoPlay=1 # 켜기`, `EnableKeyViewer＝0`을 적었을 때 경고 없이 적용되는지, `KeyViewerPressedColor=#26BFD9D9`가 그대로 읽히는지.
- 51차(v1.5.22) 인게임 확인: `OfflineMode=1`에서 선곡 화면 체류 중 메뉴 종료를 누르면 첫 번째는 차단 경고, 2초 뒤 다시 누르면 종료되는지(`종료를 다시 요청해 허용` 로그). 부팅 직후 게임이 스스로 끄지 않는지.
- 50차(v1.5.21) 인게임 확인: 조각 MP4(`video.mp4`, OBS 조각 MP4 녹화 등)를 쓴 곡에서 `endPosition ... video N.Ns` 로그가 나오고 곡이 영상 끝까지 이어지는지.
- 49차(v1.5.20) 인게임 확인: 키를 누른 채 Alt+Tab 후 돌아왔을 때 키뷰어 칸이 눌린 채 남지 않는지, 곡마다 키뷰어 라벨(`[KeyViewer] ... 키:` 로그 1회)이 정상인지.
- 48차(v1.5.19) 인게임 확인: 2P 채널(21~24)에만 찍은 BMS가 노트와 함께 로드되는지(`1P 노트 채널이 없어 2P 채널` 경고), `#PLAYLEVEL 12+` 곡이 선곡 화면에서 Lv12로 표시되는지.
- 47차(v1.5.18) 인게임 확인: 선곡 화면을 여러 번 오가도 custom 카테고리 곡 배너가 중복되지 않는지(`SongInfo가 이미 곡 목록에 있어` 로그 유무), 일부러 깨뜨린 `chart_easy.json`이 첫 노트 템플릿으로 로드되는지.
- 46차(v1.5.17) 인게임 확인: 선곡 화면 진입 직후 custom 카테고리 라벨이 다른 카테고리와 같은 배경·색으로 보이는지(`[CustomSongs] custom 카테고리 리소스 세트 생성 (배경/색 차용: all)` 로그), 결과 화면 P.A.T.C.H. 정상.
- 45차(v1.5.16) 인게임 확인: `SendGameEnd` 커스텀 곡 유출 차단 및 결과 화면(`CreateEndGameResponse`), `PlayOverlay.FindFont` 지연 복구·`Reset()` 예외 방어·`RegisterHit` NaN 차단, `CustomMedia.GetCover` 실패 커버 스로틀·`FromHEAudioClip` 인자 미바인딩, 온라인 선곡 스크롤(`SongOwnershipStore` 락 프리) 정상 동작 확인.
- 44차(v1.5.15) 인게임 확인: `PlayOverlay` 창 최소화/복원 시 UI 안전 유지, 지연 폰트 적용(`EnsureFontApplied`), `BindKeys` 재바인딩 및 `LoadRanges` NaN 차단 정상 동작 확인.
- 43차(v1.5.14) 인게임 확인: 중첩 `#RANDOM`/`#IF` BMS 차트 변환, `PatternParser.Parse(Stream)` 단독 경로 커스텀 곡 교체, `ExtendToMediaLength`의 `bgms` 다중 항목·미디어 부재 로그 정상 출력 확인.
- 42차(v1.5.13) 인게임 확인: `config.txt` 편집기 저장 중 핫리로드(공유 위반 시 이전 값 유지), `OfflineUserId` 빈 GUID/`0` 차단 경고 확인.
- 41차(v1.5.12) 인게임 확인: `CustomMedia.GetCover` 다중 스레드 커버 로딩 및 `CreateAudioClip` RIFF+WAVE 재생 정상 동작, `CurtainBypassPatches` 커튼 정리 시 중복 호출 없음 및 `SongOwnership` 원자적 저장 회귀 없음 확인.
- 40차(v1.5.11) 인게임 확인: `[GuardKey]` 보고 전용 0종 승격 경로(`CustomSongs.Of`, `OfflineSession.BuildLocalRecord`/`CreateEndGameResponse`, `SongCategoryResourceCollection.CreateFallback`/`TextResource`, `RewardManager.CreateRewardMapFallback`) 정상 동작, `OfflineUserId` 기반 RFC 4122 v5 GUID 생성 및 결과 화면 회귀 없음 확인.
- 39차(v1.5.10) 인게임 확인: `config.txt` `OfflineUserId` GUID 설정 시 `Offline.SteamId64`·`UserId` 정상 동작, `PlayOverlay.ShapeSprite` 예외 정리 및 `DestroyRoot` 재구축 안정성, BMS LNTYPE 1·#BPM 테이블 확장 슬롯 변환 확인.
- 38차(v1.5.9) 인게임 확인: 결과 화면 `OfflineSession`(`CreateRecordDirect`·`ReadMasteryRawDirect`·`EnsureSectionRecords`) 및 `custom` 카테고리 `TextResource` 정상 동작, 핫패스 5곳(`DetermineRunning`·`GetDataSet`·`Save`·`ProcessJudgeResult`·`ProcessInputEvent`) 회귀 없음 확인.
- 37차(v1.5.8) 인게임 확인: 동일 초 내 차트·음원·커버 재저장 시 핫리로드(`(Ticks, Length)` 스탬프) 즉시 반영, `MediaDuration.ReadAudio` 1회 스트림 읽기 정상 동작, `JsonMapFile` 동시 저장 무결성 확인.
- 36차(v1.5.7) 인게임 확인: `PlayAssist.ApplyAutoPlay`(`IsScorable` 격리), `BmsConverter`(`PitchNote.wav` 채널 무관·`#WAVCMD`/`#WAVVOL` 필터), `PlayOverlay`(스프라이트 여유 정리·`+0.0 ms` FAST/SLOW·유휴 `Time.time` 단락), `CustomSong.Load` 빈 값 가드, `CustomMedia` 깨진 클립 미캐시, `CustomSongs.TryCheckCustomOrReadId` 선곡 스크롤, `ModHealth` 오버로드별 필수 패치 정상 확인.
- 35차(v1.5.6) 인게임 확인: Build `26909943` (Unity `6000.3.28f1`) 실인터롭 기준 `[HookGuard] LoginProcedure.Db.UserId`·`UserNickname` 오류 없이 101개 전부 통과, `OfflineMode=1`에서 `RuntimeDatabase.UserId`(`UserId(Guid)`) 및 `UserNickname`(`Il2CppR3.ReactiveProperty<string>`) 설정 정상 동작 확인.
- 34차(v1.5.5) 인게임 확인: 커스텀 곡/오버라이드 재도전 시 `CustomCharts.Process` 지연 읽기 캐시 히트 정상 동작, `ModConfig` 핫리로드 이중 스탬프 반영, `PlayAssist.ReadTimingOffset` 로그 및 `PlayOverlay` 모양 스프라이트 깜빡임 없음 확인.
- 33차(v1.5.4) 인게임 확인: 판정바 첫 노트 이후 대기 구간 단락(`s_activeTickCount`), 재도전 시 이전 틱 즉시 소멸 및 `-0.0 ms` 미표시, 커스텀 곡 결과 화면 `ComputeAccuracy`/`ComputeMastery`/`FillSnapshot` 정상 동작.
- 32차(v1.5.3) 인게임 확인: 커스텀 곡 `Inject`(`CollectBasePatterns`) 정상 주입, 결과 화면 `SendGameEnd`(`EnsureSectionRecordsDirect`) 정상 동작, `CustomCharts` 튜플 스탬프 핫리로드 정상 반영, 소수점 `#PLAYLEVEL` BMS 정상 표시.
- 31차(v1.5.2) 인게임 확인: BGA 포함 커스텀 곡 `BGAPlayer.SetClip`(`GetVideoPlayerDirect`) 정상 재생, 결과 화면 `SendGameEnd`(`ReadFinalScoreDirect`) 점수 표시, 192분할 이상 고밀도 BMS 정상 플레이.
- 30차(v1.5.1) 인게임 확인: `CategoryCacheFactory.CreateAll` `custom` 카테고리 정상 표시, `PatternPlayer.DetermineRunning` 차트 길이(`ReadDurationDirect`) 보류 정상 동작, `JudgmentBarSide`(`Left`/`Right`/`Center`) 위치 반영, 채널 공백 포함 BMS 정상 플레이.
- 29차(v1.5.0) 인게임 확인: `OfflineMode=1`에서 `LoginProcedure.LoginAndLoadProfile` 5개 필드 개별 설정·`LoginSurface.LoginSteam` 정상 동작, `#WAV` 따옴표 포함 BMS 및 중복 난이도 `info.txt` 처리, `#RGB`/`#RGBA` 키뷰어 색상 설정, `KeyLabel` 캐시 정상 표시.
- 28차(v1.4.9) 인게임 확인: `OfflineMode=1`에서 `LoginProcedure.LoginAndLoadProfile`·`TitleDirector.LoadPrologueScene` 정상 동작, 커스텀 곡 판정 핫패스(`ResolveSongIdFromPtr`) 및 `AddressableKeyRedirect` 정상 동작, 템플릿 차트(`MakeFirstNoteChart`) 최소 길이 및 `PlayOverlay` 대기 프레임 표시 정상 여부.
- 27차(v1.4.8) 인게임 확인: `OfflineMode=1`에서 `UserSurface.GetUserProfile`·`RewardManager.Load` 정상 동작, 씬 전환 커튼 스로틀(`DismissAllCurtains`) 및 오류 팝업 스로틀(`WarnThrottled`) 첫 호출부터 정상 동작, 기존 곡 차트 오버라이드(`CustomCharts.Sanitize`) 및 BMS 변속/템플릿(`ReadDouble`) 정상 동작.
- 26차(v1.4.7) 인게임 확인: `DumpCharts=false` 상태에서 `UserData\PLATiNALAB\CustomCharts\*.json` 기존 곡 차트 오버라이드 정상 적용, 판정 텍스트가 표시 중인 상태에서 재도전/곡 시작 시 잔류 텍스트 즉시 소멸, 일반 곡·커스텀 곡 결과 화면 `SectionController.Initialize` 정상 동작.
- 25차(v1.4.6) 인게임 확인: 초기 부팅 및 선곡 화면 진입 시 커튼 스캔 및 차트 파일 탐색 지연 없음, 스로틀 정상 동작.
- 24차(v1.4.5) 인게임 확인: 경로에 특수문자/공백이 포함된 곡의 BGA 정상 재생, 커스텀 커버 로드 실패 시 VRAM 누수 없음, 오프라인 선곡 화면 락 프리 동작(선곡 스크롤 체감 반응성), BMS 동일 위치 오브젝트 안정 처리.
- 23차(v1.4.4) 인게임 확인: 3자리 wav 키를 쓰는 BMS에서 08 채널(`#BPMxx`) 변속 반영 정상 여부, `hold_start`/`long-start` 등 언더스코어·하이픈 포함 키음 파일명의 롱노트 정상 인식, 차트 스탬프 생성 및 WAV 로딩 지연 없음.
- 22차(v1.4.3) 인게임 확인: 게임 업데이트(Build 26909943) 후 커스텀 곡 주입 및 플레이 정상 여부, Addressables 일반 에셋 로딩 체감 속도 향상(FindIdIn 접두사 단락), 미리듣기 재생 및 중단(Stop) 후 곡 변경 시 음원 오염 없는지, 오버레이 재도전 시 라벨 깜빡임 해소.
- 21차(v1.4.2) 인게임 확인: 선곡 화면에서 커스텀 곡 잠금·보유 표시가 이전과 같은지(`IsCustomSong` 캐시 경로), 커버 파일 교체가 1초 안에 반영되는지, 판정바·키뷰어 정상 표시와 `[PlayOverlay] … 연속 오류` 로그가 없는지.
- 20차(v1.4.1) 인게임 확인: `OfflineMode=1` 시작 로그 `[Health] 오프라인 모드 필수 패치 정상 (7종)`, 선곡 스크롤 중 `[Curtain]` 스캔이 씬 전환 직후에만 도는지, `[SteamBypass]` 로그가 `(이후 같은 로그 생략)`·`(직전 10초간 … 생략)`으로 줄었는지. `File.Replace` 폴백은 일반 NTFS에서는 타지 않는다(경고 로그가 없어야 정상).
- 19차(v1.4.0) 인게임 확인: `OfflineMode=0` + 스팀에서 로그인·공식 곡 기록 전송·메뉴 종료가 원본대로인지, 선곡 화면 후 종료 시 `song_ownership.json` 생성, 선곡 스크롤 체감 속도. `OfflineMode=1`에서 보유 곡만 열림·미보유 잠김·결과 화면·커튼·메뉴 종료. **소유자의 config.txt에는 `OfflineMode` 키가 없으므로 기본 0(온라인)** — 오프라인 사본은 기록을 만든 뒤 `OfflineMode=1`을 추가해야 한다.
- 최신 빌드 인게임 실기 확인: `[HookGuard]`(101개 메서드), 11차 백킹 프로퍼티 폴백(직접 경로가 정상이면 호출되지 않음 — 회귀 없음만 확인), 12차 `song_ids.json` 교체 저장(`.bak` 생성) 및 곡 번호 유지, `[Native]` 자체 검증, 커스텀 곡 잠금/플레이/결과, 오토 플레이(`IsScorable` 안전장치 포함), 판정바·키뷰어·올 퍼펙트.
- 17차(v1.3.0) 인게임 확인: 시작 로그 `[SafePatcher] 패치 클래스 N개 모두 적용` + `[Health] 필수 패치 정상`, 판정바·키뷰어 표시가 이전과 같은지(색·위치·틱 페이드, 창 크기 변경 후 30프레임 안에 재배치), `music.wav`만 있는 곡의 BGM·길이 연장.
- 16차(v1.2.1) 인게임 확인: 오토 플레이 중 설정 저장 후에도 오토 플레이 유지(Save Finalizer), `#ELSE` 분기가 있는 BMS 변환 결과.
- 14차(v1.2.0) 인게임 확인: 일반 곡 잠금 표시 회귀 없음(`IsCustomId`가 등록 ID까지 확인), `OverlayScale` 배치, WAV 음원 곡 끝까지 재생, `#RANDOM` BMS 변환 경고. 오토 플레이를 공식 곡에도 켤 수 있는 범위는 소유자가 "애매하다"며 보류 — 기록 보호는 `IsScorable` 안전장치만 의존(인게임 미확인).
- 키뷰어 위치가 하단 섹션 패널과 겹치는 문제 및 일시정지 화면 위 오버레이 표시 개선.
- BMS 박자 변경(`#mmm02`)·STOP·PitchNote 인게임 판정 확인.
- 결과 화면 `SectionDetailPanelController.Initialize` NRE 원인 해소 (`OfflineSession.EnsureSectionRecords` 빈 배열 방어 적용됨, 실기 재확인 필요).
