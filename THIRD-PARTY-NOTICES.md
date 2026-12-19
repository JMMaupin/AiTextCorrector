# Third-party notices

AI Text Corrector is distributed under the [MIT License](LICENSE). The published executable
also contains the following open-source components, all distributed under the MIT License.
Their copyright notices are reproduced below, as that license requires.

| Component | Version | Copyright | Source |
| --- | --- | --- | --- |
| WPF-UI | 3.0.5 | Copyright (c) 2021-2025 Leszek Pomianowski and WPF UI Contributors | <https://github.com/lepoco/wpfui> |
| OpenAI .NET SDK (`OpenAI`) | 2.2.0 | Copyright (c) 2024 OpenAI | <https://github.com/openai/openai-dotnet> |
| Anthropic C# SDK (`Anthropic`) | 12.29.0 | Copyright 2023 Anthropic, PBC. | <https://github.com/anthropics/anthropic-sdk-csharp> |
| `System.ClientModel`, `System.Memory.Data` | 1.4.2, 6.0.1 | Copyright (c) 2015 Microsoft | <https://github.com/Azure/azure-sdk-for-net> |
| `Microsoft.Extensions.AI.Abstractions` | 10.5.1 | Copyright (c) .NET Foundation. All rights reserved. | <https://github.com/dotnet/extensions> |
| Whisper.net (`Whisper.net`) | 1.9.1 | Copyright (c) 2024 sandrohanea | <https://github.com/sandrohanea/whisper.net> |
| NAudio (`NAudio.Core`, `NAudio.WinMM`, `NAudio.Wasapi`) | 2.2.1 | Copyright (c) 2023 Mark Heath | <https://github.com/naudio/NAudio> |
| `Microsoft.Extensions.DependencyInjection.Abstractions`, `Microsoft.Extensions.Logging.Abstractions`, `System.IO.Pipelines`, `System.Net.ServerSentEvents`, `System.Text.Encodings.Web`, `System.Text.Json` | 8.0.x / 10.0.x | Copyright (c) .NET Foundation and Contributors | <https://github.com/dotnet/runtime> |

The dictation feature also downloads, at the user's request and outside the executable, the
following MIT-licensed components: the native whisper.cpp / ggml libraries packaged by Whisper.net
(`Whisper.net.Runtime`, `Whisper.net.Runtime.Vulkan`, `Whisper.net.Runtime.Cuda.Windows`,
`Whisper.net.Runtime.Cuda12.Windows`, `Whisper.net.Runtime.NoAvx` 1.9.1, only those the computer
can run; Copyright (c) 2023-2024 The ggml
authors, <https://github.com/ggml-org/whisper.cpp>), and the Whisper model weights converted to
the ggml format (Copyright (c) 2022 OpenAI, <https://github.com/openai/whisper>,
<https://huggingface.co/ggerganov/whisper.cpp>).

## MIT License

The text below applies to each component listed above, with its own copyright notice.

```text
Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```
