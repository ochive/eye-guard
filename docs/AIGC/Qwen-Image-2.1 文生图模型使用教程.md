# Qwen-Image-2.1 文生图使用教程

## 1. 模型简介

Qwen-Image-2.1 是文生图模型，提供 OpenAI 兼容的 `/v1/images/generations` 接口，支持中英文及中英混合提示词。

## 2. 服务信息

| 项目 | 值 |
|---|---|
| 地址 | `http://172.16.1.112:8095` |
| 模型名（`model` 字段填这个） | `qwen-image-2.1` |
| 认证 | **无需认证**（api_key 随便填，如 `EMPTY`） |
| 出图耗时 | 1024×1024 / 50 步 ≈ **21 秒**；调用方请把超时设为 ≥120 秒 |

## 3. OpenAI SDK 配置参数说明

```python
from openai import OpenAI

client = OpenAI(
    base_url="http://172.16.1.112:8095/v1",  # 注意带 /v1
    api_key="EMPTY",                          # 服务端不校验，占位即可
    timeout=120,                              # 出图较慢，必须放大超时
    max_retries=1,
)
```

| 参数 | 说明 |
|---|---|
| `base_url` | 必须以 `/v1` 结尾；SDK 会在其后拼接 `/images/generations` |
| `api_key` | 任意非空字符串（服务端无鉴权），习惯写 `EMPTY` |
| `timeout` | **≥120 秒**。默认 600 秒也可以；小于实际出图时间会报 timeout |
| `max_retries` | 建议 0–1。图像生成是长请求，盲目重试会排队加剧 |

## 4. 模型调用参数说明（请求体字段全表）

`POST /v1/images/generations`，JSON 请求体。**加粗**为常用项。

| 字段 | 类型 | 默认 | 说明 |
|---|---|---|---|
| **`prompt`** | str | 必填 | 画面文字描述（支持中英文，中英混合提示词效果好） |
| **`model`** | str | 服务端默认模型 | 填 `qwen-image-2.1`；省略也行 |
| **`size`** | str | 模型默认（1328×1328） | `"宽x高"` 格式，任意尺寸均可（如 `1024x1024`、`832x1216`） |
| **`num_inference_steps`** | int | 模型默认 | 采样步数，1–200。**50 为官方推荐值**；步数越大越慢 |
| **`true_cfg_scale`** | float | 模型默认 | 真实 CFG 强度，0–20。**1.0 = 不做 CFG（最快）**；>1 会显著变慢（双倍前向） |
| **`negative_prompt`** | str | None | 负向提示词（不想要的内容），仅在 `true_cfg_scale>1` 时生效 |
| **`seed`** | int | 随机 | 随机种子，固定后同参数可复现 |
| `n` | int | 1 | 一次生成几张，1–10。⚠️ 时间线性叠加，建议仍用 n=1、并发多请求 |
| `response_format` | str | `b64_json` | `b64_json`=返回 Base64；`file`=直接返回**二进制图片流**；`url` 未实现 |
| `guidance_scale` | float | 模型默认 | 普通 CFG 强度 0–20（与 `true_cfg_scale` 二选一即可，Qwen-Image 用后者） |
| `flow_shift` | float | 模型默认 | 流匹配调度器 sigma shift，一般不用动 |
| `bot_task` | str | None | 任务模式（如 `cot` 思维链生成），仅部分 diffusion 模型支持 |
| `system_prompt` / `use_system_prompt` | str | None | 自定义/预设系统提示词（`dynamic`/`en_vanilla`/`en_recaption`/`en_think_recaption`/`en_unified`/`custom`），一般不用 |
| `generator_device` | str | 推理设备 | seed 生成器所在设备（`cpu`/`cuda`），一般不用 |
| `extra_params` | dict | None | 透传给模型 `extra_args` 的模型私有参数 |
| `lora` | dict | None | 按请求加载 LoRA（需服务端已配置），当前未配置 |
| `user` | str | None | 调用方标识，仅用于日志 |
| `layers` | int | None | 分层输出（2–10），仅分层图像模型支持，本模型不支持 |

> **推荐起步配置**：`num_inference_steps=50, true_cfg_scale=1.0`（冒烟实测 21 秒/张）。
> 想要更强提示词遵循可试 `true_cfg_scale=4.0`，但耗时会接近翻倍。

## 5. HTTP 请求方式说明

### 5.1 请求

```
POST http://172.16.1.112:8095/v1/images/generations
Content-Type: application/json
```

### 5.2 响应（`response_format=b64_json`，默认）

```json
{
  "created": 1791554905,
  "data": [
    { "b64_json": "iVBORw0KGgo...（Base64 的 PNG）..." }
  ],
  "size": "1024x1024"
}
```

把 `data[0].b64_json` 做 Base64 解码即得 PNG 文件。

### 5.3 curl 示例

```bash
curl http://172.16.1.112:8095/v1/images/generations \
  -H "Content-Type: application/json" \
  -d '{
    "model": "qwen-image-2.1",
    "prompt": "一只卡通小熊猫坐在竹林里，温馨插画风格，暖色调",
    "size": "1024x1024",
    "num_inference_steps": 50,
    "true_cfg_scale": 1.0,
    "seed": 42
  }' | python -c "import sys,json,base64;open('out.png','wb').write(base64.b64decode(json.load(sys.stdin)['data'][0]['b64_json']))"
```

### 5.4 Python OpenAI SDK 示例

```python
import base64
from openai import OpenAI

client = OpenAI(base_url="http://172.16.1.112:8095/v1", api_key="EMPTY", timeout=120)

resp = client.images.generate(
    model="qwen-image-2.1",
    prompt="一只卡通小熊猫坐在竹林里，温馨插画风格，暖色调",
    size="1024x1024",
    seed=42,
    extra_body={                       # diffusion 扩展参数走 extra_body
        "num_inference_steps": 50,
        "true_cfg_scale": 1.0,
    },
)
open("out.png", "wb").write(base64.b64decode(resp.data[0].b64_json))
```

### 5.5 Python requests 原生示例（不依赖 openai 库）

```python
import requests, base64

r = requests.post(
    "http://172.16.1.112:8095/v1/images/generations",
    json={
        "model": "qwen-image-2.1",
        "prompt": "一只卡通小熊猫坐在竹林里，温馨插画风格",
        "size": "1024x1024",
        "num_inference_steps": 50,
        "true_cfg_scale": 1.0,
        "seed": 42,
    },
    timeout=120,
)
r.raise_for_status()
open("out.png", "wb").write(base64.b64decode(r.json()["data"][0]["b64_json"]))
```

### 5.6 `response_format=file`：直接拿二进制

```python
r = requests.post(
    "http://172.16.1.112:8095/v1/images/generations",
    json={"model": "qwen-image-2.1", "prompt": "...", "response_format": "file",
          "num_inference_steps": 50, "true_cfg_scale": 1.0},
    timeout=120,
)
open("out.png", "wb").write(r.content)   # 响应体就是 PNG 文件本身
```

### 5.7 Java HttpClient 示例

```java
// ⚠️ 必须 HTTP/1.1：JDK HttpClient 默认 HTTP/2，h2c 升级会被该服务拒绝
HttpClient client = HttpClient.newBuilder().version(HttpClient.Version.HTTP_1_1)
        .connectTimeout(Duration.ofSeconds(10)).build();

String body = """
    {"model":"qwen-image-2.1","prompt":"一只卡通小熊猫坐在竹林里，温馨插画风格",
     "size":"1024x1024","num_inference_steps":50,"true_cfg_scale":1.0,"seed":42}
    """;
HttpRequest req = HttpRequest.newBuilder(URI.create("http://172.16.1.112:8095/v1/images/generations"))
        .header("Content-Type", "application/json")
        .timeout(Duration.ofSeconds(120))
        .POST(HttpRequest.BodyPublishers.ofString(body, StandardCharsets.UTF_8)).build();

HttpResponse<byte[]> resp = client.send(req, HttpResponse.BodyHandlers.ofByteArray());
// resp.statusCode()==200 时，resp.body() 即 PNG 二进制（response_format=file）；
// 若用默认 b64_json，则把响应体当 JSON 解析后 Base64 解码 data[0].b64_json
```

### 5.8 错误码

| HTTP 码 | 含义 | 处理建议 |
|---|---|---|
| 200 | 成功 | — |
| 400 | 参数错误（如 size 格式不是 `宽x高`、steps 超出 1–200） | 看响应体 `error.message` |
| 500 | 模型推理失败 | 重试一次；连续失败查看服务端日志 |
| 503 | 服务未就绪/正在启动 | 冷启动约 1–2 分钟，稍后重试 |

### 5.9 注意事项

1. **超时**：所有调用方（网关、反向代理、客户端 HTTP 请求）超时都要 ≥120 秒。
2. **并发**：单卡 A100 建议并发 ≤2 路请求，更多请求会在服务端排队。耗时敏感或用户交互场景建议走"提交任务→轮询"的异步封装。
3. **显存**：生成峰值约 39.5GB/40GB，是该机独占卡，不要与其他大模型混部。
4. **文件大小**：1024×1024 PNG 约 4MB，b64 后约 5.5MB——调用方注意响应体大小。
