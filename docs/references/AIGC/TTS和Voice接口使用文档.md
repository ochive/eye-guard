# TTS 语音服务接口使用文档

> 两台引擎均 **OpenAI 兼容、内网直连、无鉴权**。OpenAI SDK 强制要填 `api_key` 时随便填 `"EMPTY"`。
> 本文所有示例均为服务器实测通过的写法。网页版封装 API 见文末附录。

---

## 1. 引擎清单与通用约定

| 服务 | 模型 | 端口 | Base URL | 合成接口 | 输出规格 |
| --- | --- | --- | --- | --- | --- |
| **TTS-A 预设音色** | Qwen3-TTS-12Hz-1.7B-CustomVoice | 8091 | `http://172.16.1.112:8091/v1` | `POST /v1/audio/speech` | 24000Hz 单声道 PCM16 |
| **TTS-B 声音克隆** | IndexTTS-2.5 | 8092 | `http://172.16.1.112:8092/v1` | `POST /v1/audio/speech` | 22050Hz 单声道 |

**通用注意事项**：

- **判活别只看 `/v1/models`**：vLLM 先注册路由后加载权重，models 返回 200 不代表可用——**必须真发一次合成请求**确认；
- 每次服务重启后**首个请求**较慢（CUDA Graph 捕获），上线前发一句短文本预热；
- 超时建议 60~180 秒；两引擎输出采样率不同（24000 vs 22050），下游混用需重采样；
- 错误统一为 JSON：`{"error": {"message": "..."}}`，参数非法返回 400 并在 message 里列出合法值。

---

## 2. TTS-A：Qwen3-TTS 预设音色（:8091）

### 2.1 请求参数

`POST /v1/audio/speech`，`Content-Type: application/json`：

| 字段 | 类型 | 必填 | 说明 |
| --- | --- | --- | --- |
| `model` | string | 是 | 固定 `qwen3-tts` |
| `input` | string | 是 | 待合成文本 |
| `voice` | string | 否 | 音色名，不传用默认。可用音色：`aiden` `dylan` `eric` `ono_anna` `ryan` `serena` `sohee` `uncle_fu` `vivian`（大小写不敏感；传错 400 且 message 列出全部合法值） |
| `instructions` | string | 否 | **语气/情感提示**，自然语言，如「用平静自然的语气说」 |
| `speed` | float | 否 | 0.25–4.0，默认 1.0 |
| `language` | string | 否 | `Chinese` / `English` |
| `seed` | int | 否 | 固定随机种子，同文本同参数可复现 |
| `sample_rate` | int | 否 | 默认原生 24000 |
| `response_format` | string | 否 | `wav`/`pcm`/`flac`/`mp3`/`opus`，默认 `wav` |
| `stream` | bool | 否 | 流式开关，配合 `stream_format` |
| `stream_format` | string | 否 | 流式时**必须显式传 `"audio"`**（只传 `stream:true` 得到的是 SSE 事件不是音频字节） |

> ⚠️ 字段名是 `instructions`——写成旧版 `instruct` 会**静默失效**（不报错但不生效）。
> ⚠️ 该引擎**没有独立 pitch 参数**，语调由 voice + instructions 决定。

### 2.2 整条合成示例

```bash
curl -X POST http://172.16.1.112:8091/v1/audio/speech \
  -H 'Content-Type: application/json' \
  -d '{"model":"qwen3-tts","input":"这是一段示例文本，用于验证语音合成效果。",
       "voice":"serena","speed":1.0,
       "instructions":"用平静、清晰、自然的语气说",
       "language":"Chinese","response_format":"wav"}' \
  -o out.wav
```

响应为二进制音频流（`audio/wav`），响应头附 token 统计（`x-vllm-omni-input-tokens` 等）。

### 2.3 流式合成

```python
import httpx

payload = {"model": "qwen3-tts", "input": "较长的一段文本……",
           "voice": "serena", "response_format": "pcm",
           "stream": True, "stream_format": "audio"}   # 缺一不可
with httpx.post("http://172.16.1.112:8091/v1/audio/speech",
                json=payload, timeout=180) as r:
    for chunk in r.iter_bytes():   # 边合成边收 PCM 分片
        play(chunk)
```

流式三条硬规则（实测）：

1. `stream_format` 必须 `"audio"`；流式时 `response_format` 只能 `pcm` 或 `wav`；
2. PCM 流式响应的采样率/位宽等规格在 **`X-Audio-*` 响应头**（跨域场景记得 `expose_headers`）；
3. 🔴 **流式不支持变速**：`speed ≠ 1.0` 的流式请求直接 400（`Streaming is not supported with speed adjustment`）。要变速只能整条合成。

---

## 3. TTS-B：IndexTTS-2.5 声音克隆（:8092）

### 3.1 请求参数

`POST /v1/audio/speech`，`Content-Type: application/json`：

| 字段 | 类型 | 必填 | 说明 |
| --- | --- | --- | --- |
| `model` | string | 是 | 固定 `indextts-2.5` |
| `input` | string | 是 | 待合成文本 |
| `ref_audio` | string | 是 | 参考音频，三种形式：① `file:///data/zls/...`（**服务器本地路径必须在 `/data/zls` 下且带 `file://` 前缀**）② `http(s)://...` ③ `data:...`（base64 内联） |
| `ref_text` | string | 强烈建议 | 参考音频的**逐字转写**——显著提升克隆稳定性与发音准确性 |
| `language` | string | 否 | `zh` / `en` / `ja` / `ko` / `yue`，默认 `zh` |
| `speed` | float | 否 | 默认 1.0 |
| `response_format` | string | 否 | 默认 `wav` |

> 输出 22050Hz 单声道；**并发上限 4 路/阶段**（DiT 扩散计算重），超出排队不报错。
> 参考音频质量决定克隆上限：5~15 秒、干净无噪音的单人语音效果最佳。

### 3.2 示例

```bash
curl -X POST http://172.16.1.112:8092/v1/audio/speech \
  -H 'Content-Type: application/json' \
  -d '{"model":"indextts-2.5",
       "input":"这是一段用于验证声音克隆效果的示例文本。",
       "ref_audio":"file:///data/zls/TTS/refs/example.wav",
       "ref_text":"参考音频对应的原文",
       "language":"zh","response_format":"wav"}' \
  -o clone.wav
```

用 `data:` 内联时（免上传，适合临时脚本）：

```python
import base64, requests
b64 = base64.b64encode(open("ref.wav", "rb").read()).decode()
payload = {"model": "indextts-2.5",
           "input": "要合成的话",
           "ref_audio": f"data:audio/wav;base64,{b64}",
           "ref_text": "参考音频的原话", "language": "zh"}
wav = requests.post("http://172.16.1.112:8092/v1/audio/speech",
                    json=payload, timeout=180).content
```

> 克隆真人声音必须取得本人授权。

---

## 4. 选型建议

| 场景 | 用哪个 |
| --- | --- |
| 产品固定音色、需要较高采样率、低延迟流式或情绪控制 | **TTS-A（8091）** |
| 需要模仿某个特定人的音色（有本人授权的参考音频） | **TTS-B（8092）** |
| 高并发生产链路 | TTS-A（并发上限更高） |

---

## 5. 固定文案预生成建议

产品中的旁白、说明、提示、标题等固定文案，不走实时 TTS：使用 8091 离线批量合成静态音频，随应用包发布或静态托管，运行时只播放文件。

- 预生成流程、时长筛选、清单格式和播放层降级策略见 [`语音预生成规范.md`](./语音预生成规范.md)；
- 直连 8091 编写脚本时，必须实现三道保护：**预检模型存在**、**首请求预热**、**时长闸门 + 换 seed 重试**（该模型对某些「文本 × seed」组合会拖慢到 30 秒以上）；
- 非流式整条合成，不要在批量任务里使用流式接口；`seed`、语速和时长建议记录到清单中，便于复现和复听。

---

## 6. 附录：网页版封装 API（:8120，带鉴权）

面向应用集成的封装层（自动落库/落盘/历史管理），token 放请求头 `token: <...>`（注册/登录获得，7 天有效）：

| 接口 | 方法 | 说明 |
| --- | --- | --- |
| `/api/auth/register` `/api/auth/login` | POST | `{"username","password"}` → `{"token"}` |
| `/api/conversations` | GET/POST | 对话列表 / 新建（`{"mode":"qwen"\|"index","title"}`） |
| `/api/conversations/{id}` | DELETE | 删除对话及其全部记录和音频 |
| `/api/synthesize` | POST | `{"mode","conversation_id","text","params"}` → 合成并入库，返回音频 URL 与耗时等 |
| `/api/utterances?conversation_id=` | GET | 某对话的合成历史（含音频地址，可回放） |
| `/api/refs` | GET/POST | 参考音频列表 / 上传（multipart `file` 字段） |
| `/api/health` | GET | 三项健康：`{"qwen":{},"index":{},"mysql":{}}` |

门户参数校验失败返回 400，引擎不可达返回 502（健康灯同步变红）。
