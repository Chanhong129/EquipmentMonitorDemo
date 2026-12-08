# EquipMonitor Pro — 설비 통신 모니터링 데모

C# **WPF (.NET 9)** 로 만든 **장비·설비 통신 모니터링 프로그램** 포트폴리오 샘플입니다.
시리얼(RS-232/485), TCP/IP, Modbus TCP/RTU 장비에서 데이터를 수집해 실시간 화면·그래프·알람으로 보여주고,
SQLite DB 저장/조회, CSV·엑셀 내보내기, MES(REST API) 전송까지 한 번에 시연합니다.

> **실제 장비가 없어도 바로 실행됩니다.** 기본값이 *시뮬레이터 모드* 라서, PC 안에 가상 장비(Modbus TCP 슬레이브, TCP 서버,
> 가상 RS-485 계량기, 가상 Modbus RTU 인버터, Mock MES 서버)가 함께 떠서 실제 통신 코드 경로 그대로 동작합니다.

![대시보드](docs/screenshots/01_dashboard.png)

## 주요 기능

| 기능 | 내용 | 크몽 패키지 |
|---|---|---|
| 통신 1종 연결 | Serial(RS-232/485) · TCP/IP Client · Modbus TCP · Modbus RTU 중 선택, 포트/Baud/Parity/Data/Stop bit, IP/Port, Slave ID 설정 | **기본** |
| 통신 로그 | 실제 송수신 바이트를 TX/RX HEX + ASCII 로 표시 (Modbus MBAP 헤더, RTU CRC16 포함), 장비별 필터·일시정지 | **기본** |
| 파일 저장 | 조회 결과 CSV(엑셀 한글 호환 UTF-8 BOM) 저장 | **기본** |
| 실시간 GUI 모니터링 | 태그 카드(현재값·한계 바·상태색), 장비 상태 램프(ONLINE/RUN/FAULT/DOOR), KPI | **표준** |
| 실시간 트렌드 그래프 | 최근 5분 트렌드 (ScottPlot) | **표준** |
| 알람 | 상/하한(히스테리시스 1%) + 통신 끊김 알람, 발생/확인(ACK)/복귀 상태 관리, 이력 | **표준** |
| DB 저장/조회 | EF Core + SQLite 에 측정값(1초)·알람 저장, 기간·태그별 조회 + 결과 그래프 | **표준** |
| 엑셀 내보내기 | ClosedXML 로 .xlsx 저장 (헤더 서식, 자동 필터, 틀 고정) | **표준** |
| 다중 장비 | 장비 4대를 동시에 독립 폴링, 끊기면 3초 간격 자동 재연결 | **프리미엄** |
| PLC 연동 | Modbus TCP/RTU 로 PLC·인버터 레지스터 읽기 (레지스터 맵·스케일 설정) | **프리미엄** |
| MES / REST API | 현재값 스냅샷을 JSON 으로 POST (Bearer 토큰, 주기 자동 전송, 응답 표시) | **프리미엄** |

### 기본 장비 구성 (시뮬레이터)

| 장비 | 통신 | 데이터 |
|---|---|---|
| PLC-01 사출성형기 | Modbus TCP `127.0.0.1:5020`, Unit 1, HR 0~5 | 금형 온도, 유압 압력, 냉각수 유량, 스핀들 rpm, 진동, 상태 워드(RUN/FAULT/DOOR) |
| CHILLER-02 냉각기 | TCP/IP ASCII `127.0.0.1:5021` (`RD` → `CT=..;CF=..`) | 냉각수 온도, 순환 유량 |
| SCALE-03 계량기 | RS-485 ASCII (`W?` → `ST,GS,+0000.00kg`) | 호퍼 중량 (충전/배출 사이클, 가끔 과충전) |
| INVERTER-04 인버터 | Modbus RTU, Slave 2, 19200 8E1 | 출력 주파수, 출력 전류 |

시뮬레이터는 주기 변동 + 노이즈 + 가끔 발생하는 이상 이벤트(온도 상승, 유량 저하 등)를 만들어 실제처럼 알람이 발생합니다.
시뮬레이터 모드를 끄면 같은 드라이버가 실제 COM 포트 / 실제 IP 로 연결됩니다.

## 실행 방법

필요: Windows 10/11, **.NET 9 SDK** (Visual Studio 2022 17.12 이상이면 포함)

```powershell
cd EquipmentMonitorDemo
dotnet build -c Release
dotnet run --project src/EquipMonitor -c Release
```

또는 Visual Studio 2022 에서 `EquipmentMonitorDemo.sln` 을 열고 **F5**.

- 실행하면 자동으로 수집이 시작됩니다 (상단 `수집 정지/시작` 버튼).
- 설정 파일: `%LocalAppData%\EquipMonitorDemo\settings.json` ([연결 설정] → `설정 저장` 시 생성)
- DB 파일: `%LocalAppData%\EquipMonitorDemo\equipmonitor.db`
- 포트폴리오 자료 자동 촬영: `EquipMonitor.exe --capture docs\screenshots` (약 2분, 화면 밖에서 렌더링 후 자동 종료)

## 화면

| 연결 설정 (Modbus TCP) | 연결 설정 (Modbus RTU / RS-485) |
|---|---|
| ![](docs/screenshots/02_connection.png) | ![](docs/screenshots/02b_connection_rtu.png) |

| 알람 | 통신 로그 (TX/RX HEX) |
|---|---|
| ![](docs/screenshots/03_alarms.png) | ![](docs/screenshots/04_commlog.png) |

| 데이터 조회 · 엑셀 | MES / REST API |
|---|---|
| ![](docs/screenshots/05_history.png) | ![](docs/screenshots/06_api.png) |

데모 영상: [`docs/demo.mp4`](docs/demo.mp4) (28초) · 내보내기 샘플: [`docs/samples`](docs/samples)

## 프로젝트 구조

```
EquipmentMonitorDemo/
├─ EquipmentMonitorDemo.sln      클래식 .sln (VS2022)
├─ global.json                   .NET 9 SDK 고정 (rollForward: latestFeature)
├─ src/EquipMonitor/
│  ├─ Models/        장비·태그 설정, 통신 로그 모델
│  ├─ Comm/          드라이버 (ModbusTcp, ModbusRtu, TcpAscii, SerialAscii), HEX 로깅 스트림
│  ├─ Simulation/    가상 공정 모델, Modbus TCP 슬레이브, TCP 서버, 가상 RTU/계량기, Mock MES
│  ├─ Services/      수집 엔진, DB(EF Core), 엑셀/CSV, REST, 설정
│  ├─ Data/          AppDbContext, 엔티티
│  ├─ ViewModels/    MVVM (CommunityToolkit.Mvvm)
│  ├─ Views/         화면 (XAML), 차트 헬퍼
│  └─ Themes/        다크 인더스트리얼 테마
└─ docs/             스크린샷, 데모 영상, 크몽 등록 초안, 내보내기 샘플
```

## 사용 라이브러리 (모두 무료/오픈소스)

- [NModbus](https://github.com/NModbus/NModbus) — Modbus TCP/RTU 마스터·슬레이브
- System.IO.Ports — 시리얼 통신
- Microsoft.EntityFrameworkCore.Sqlite — DB
- [ClosedXML](https://github.com/ClosedXML/ClosedXML) — 엑셀(.xlsx)
- [ScottPlot](https://scottplot.net) — 실시간 그래프
- [MaterialDesignInXamlToolkit](https://github.com/MaterialDesignInXAML/MaterialDesignInXamlToolkit) — UI 테마
- CommunityToolkit.Mvvm — MVVM

## 결정 사항 / 참고

- 회사·고객 코드 없이 처음부터 새로 작성한 데모입니다. 장비 이름과 데이터는 모두 가상입니다.
- 스크린샷의 REST 응답은 PC 내부 Mock MES 서버 응답입니다 (httpbin.org 프리셋도 동작 확인).
- 수집 중 바꾼 연결 설정은 `수집 정지 → 수집 시작` 시 적용됩니다.
