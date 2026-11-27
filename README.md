# 밤을 달리는 빛 — Night Run

Unity 6000.3.23f1 / URP 17.3.0. 수업 예제의 Particle System과 Phase 기반 연출을 확장한 불꽃놀이 과제.

## 실행

1. `Assets/NightRun/Scenes/NightRun.unity` 열기.
2. Play를 누르면 자동 공연 시작.
3. `Night Run > Playback` 메뉴에서 처음부터 재생, 일시정지/재개, 마지막 구간 미리보기.

현재 추가된 `夜に駆ける.mp3`(261.072초)가 연결되어 있습니다. PCM 파형의 주파수별 변화량을 분석한 템포는 약 **130 BPM**, 박자 위치는 **565개**입니다. 총 **390개 폭발** 중 17초 미만은 데시벨별로 수정한 연출, 17초 이상은 데시벨 조건 적용 전의 기존 연출을 사용합니다. 17초 연결부에서는 17.03초와 17.50초 폭발을 생략하고, 17.97초 폭발을 위한 로켓을 17.05초에 발사합니다. 앞 구간의 잔상과 수면 반사는 연결부에서 서서히 사라집니다.

## 평균 데시벨에 따른 연출

음원의 양 채널을 0.5초 단위 RMS dBFS로 분석하고 각 구간 데시벨의 시간 가중 산술평균을 사용합니다. 무음은 -80 dBFS로 제한합니다. 현재 음원의 평균은 약 **-10.89 dBFS**입니다. 이 값은 디지털 오디오 파일의 상대 레벨이며 실제 스피커나 주변 환경에서 측정한 소음 데시벨이 아닙니다. **17초 미만에 한해** 폭발 시점의 구간 데시벨이 평균보다 낮으면 청록색 하나, 크기 0.58, 최소 2.2초 간격을 사용합니다. 이 간격은 음악이 커지는 경계에서도 지킵니다. 평균 이상은 다섯 가지 색, 네 가지 모양과 0.95~1.35 크기, 최소 0.38초 간격의 연속 발사와 일부 동시 폭발을 사용합니다. 평균과 정확히 같은 값은 평균 이상으로 처리합니다. 17초 연결부 외에는 이미 발생한 불꽃의 잔상이 다음 구간에 남을 수 있습니다.

`Documentation/music-analysis.json`의 `dbWindowSeconds`, `dbWindows`, `averageDb`와 `Documentation/choreography.csv`의 각 폭발 시각·dBFS·구간 분류에서 적용 결과를 확인할 수 있습니다. CSV의 17초 이후 구간 분류는 측정값만 기록하며 데시벨별 연출이 적용된다는 의미는 아닙니다. 다른 음악으로 교체하면 데시벨 데이터를 다시 분석해야 합니다.

## BGM 연결

- 기준 곡: YOASOBI, 夜に駆ける / 밤을 달리다.
- 사용자가 지정한 링크: https://www.youtube.com/watch?v=by4SYYWlhEs
- 로컬 MP3/WAV/OGG를 `Assets/NightRun/Audio`에 가져옵니다.
- Project에서 해당 AudioClip 선택 → `Night Run > Assign selected AudioClip as BGM`.
- 또는 Hierarchy의 `Night Run - Show Director`에서 `Bgm` 필드에 드래그합니다.
- 음원을 바꾼 경우 `Night Run > Analyze BGM and rebuild choreography`로 새 파일을 분석합니다. 음원의 Load Type은 `Decompress On Load`여야 합니다.
- `Music Timing Offset`은 전체 폭발 시점을 최대 ±0.15초 미세 조정합니다. 기본값 0은 파형 분석 시각 그대로입니다.
- `Choreography Seed`는 박자를 유지한 채 배치 조합을 변경합니다. 같은 값으로 재시작하면 같은 공연이 재현됩니다.
- 유튜브 URL은 AudioClip이 아니므로 프로젝트에서 직접 재생하지 않습니다.

## 구성

- `NightRunShow.cs`: DSP 시간 기준 발사 및 파티클 수동 진행, 가변 상승 시간의 역산, 늦어진 프레임 보정, Death 폭발, 수명 기반 풀 회수, 일시정지/재시작, 종료 암전, 12개 효과음 채널. 파티클은 오디오 경과 시간을 최대 1/120초 단계로 따라가며, 별도의 프레임 시간 누적을 사용하지 않습니다.
- `MusicAnalyzer.cs`: 실제 AudioClip PCM의 512샘플 FFT / 약 10ms 간격 spectral flux와 RMS 분석. 템포·위상 탐색, 박자 근처 어택 보정, 구간 강약을 에셋에 저장.
- `MusicBeatMap.asset`: 연결된 음원의 565개 박자 시각과 강약 데이터. 분석은 Editor에서 한 번 수행하며 런타임 FFT는 없습니다.
- `BeatChoreography.cs`: 8박 단위로 교대·응답·상승 연쇄·주불꽃과 보조 불꽃·비대칭 군집·부채꼴·높낮이 대비·여백 패턴 혼합. 한 구간에서도 네 종류를 섞고 폭발 반경, 높이, 좌우/깊이, 상승 시간을 변화시킵니다.
- `NightRunBuilder.cs`: Unity Editor API로 프리팹·무대·VolumeProfile·신 생성. 재생 기능은 이 Editor 스크립트에 의존하지 않습니다.
- `Prefabs`: Peony(원형), Halo(링), Willow(금빛 낙하), Stardust(잔불).
- `Reference`: 수업 저장소의 원본 불꽃 프리팹·재질·텍스처. 원본은 Built-in 재질과 외부 스크립트 참조를 포함하므로 실제 공연에는 변환된 `Prefabs/NR_*` 사용.
- `Settings/NightAtmosphere.asset`: Bloom, Neutral Tonemapping, Vignette.
- `Screenshots`: 실제 Editor Play 모드에서 캡처한 화면.

`Night Run > Build performance scene`은 생성된 신과 프리팹을 기본값으로 다시 작성하는 제작 명령입니다. 수동 연출 수정 후에는 백업 없이 다시 실행하지 마세요. 기존 SampleScene은 유지합니다.

## 연출 의도

밤하늘을 가로지르는 빛의 이동으로 곡의 속도감을 표현합니다. 작은 교대 발사에서 시작해 좌우 연쇄, 링, 대칭 폭발로 확장하고 마지막은 금빛 잔광으로 끝냅니다. 낮은 도시 실루엣과 수면은 불꽃의 규모를 보여주는 배경이며, 후반에는 카메라 시야가 완만하게 넓어집니다.

## 활용 출처

- 수업: https://princeodsclasses.github.io/capstonegameengine1/class11.html#/17
- 코드·리소스: https://github.com/princeodsClasses/HandsOnPractice
- 기준 커밋: `bdffd2f5de97b4e9ee52f51ae9addbe517a7f185`
- `FireworksController.cs`의 Phase/시작 시간/프리팹 재생 구조를 `NightRunShow.cs`로 확장.
- `FX_Fireworks_01`, `FX_Fireworks_08`의 ParticleSystem 설정을 EditorUtility.CopySerialized로 복사한 뒤 단발 발사·Death 연결·World 공간·URP 재질로 재설정.
- 원본 Fireworks 텍스처와 FireworksExp1~4 효과음 재사용.
- 기존 AudioManager의 BGM/SFX 분리 개념을 참고하되, 해당 매니저의 Resources/Mixer/Singleton 의존성을 새 프로젝트에 요구하지 않는 독립 AudioSource 구조로 구현.
- 기존 예제 신 전체를 이식하지 않고 현재 URP 프로젝트에 독립 공연 신을 생성했습니다.

## 분석과 검증 기록

저음 리듬 연출 변경 사항: AudioClip의 43–258 Hz 대역 타격 강도를 박자별로 분석해 저장했고, 강도와 구간 음량을 사용해 불꽃의 수와 크기를 조절합니다. 이 대역은 저음 타격의 근사치이며 특정 악기만 분리한 것은 아닙니다. 다른 음원으로 바꾸면 Unity에서 `Night Run > Analyze BGM and rebuild choreography`를 다시 실행해야 합니다.

각 저음 폭발은 박자 주변 저음 공격의 시작점에 맞추고, 중음역 보조 폭발도 공격 피크의 시작점에 맞춥니다. 프레임 간격은 약 10ms이며, 이는 음원 분리나 청취 평가가 아닌 혼합 음원의 신호 분석입니다.

키보드 반주에 대응하는 보조 연출은 300 Hz–3 kHz 대역의 강한 공격음 중 일부를 선택해 생성합니다. 해당 대역에는 키보드 외에 보컬과 다른 악기도 포함되므로, 특정 악기를 분리하거나 모든 키보드 음을 검출했다고 볼 수 없습니다. 조용한 구간은 더 긴 최소 간격과 작은 불꽃을 적용합니다.

- `Documentation/music-analysis.json`: 템포, 박자, 어택, 강약 분석 결과.
- `Documentation/choreography.csv`: 폭발/발사 시각, 종류, 위치, 높이, 크기, 상승 시간과 패턴.
- `Documentation/beat-playback-validation.json`: 실제 오디오와 폭발 입자의 구간별 재생 검증 결과.

검증 결과의 `maxExplosionError`는 입자 나이로 역산한 생성 시각 오차이고, `maxPresentationDelay`는 첫 화면 프레임에서 관측한 지연입니다. 두 값을 분리해 Editor 프레임 정지와 실제 연출 시계 오차를 구별합니다.

자동 박자 추정은 곡의 모든 가사·악기 악센트를 사람이 지정한 연출과 동일하게 해석하지는 않습니다. 현재는 검출된 박자에 맞춘 공연이며, 특정 가사나 악기 솔로에 맞춘 추가 연출 및 standalone 플랫폼 빌드는 별도 작업입니다.
