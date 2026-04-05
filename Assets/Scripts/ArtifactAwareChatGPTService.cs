/*
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using ChatdollKit.LLM;

namespace ChatdollKit.LLM.ChatGPT
{
    public class ArtifactAwareChatGPTService : ChatGPTService
    {
        [Header("Artifact intent routing")]
        [SerializeField]
        private bool enableArtifactIntentRouting = true;

        [SerializeField]
        private ArtifactIntentAgent artifactIntentAgent;

        [SerializeField]
        private bool debugIntentRouting = true;

        [TextArea(10, 30)]
        [SerializeField]
        private string baseArtifactOutputRules = "";

        public ArtifactIntentDecision LastIntentDecision { get; private set; } = ArtifactIntentDecision.None();

        private void Reset()
        {
            artifactIntentAgent = GetComponent<ArtifactIntentAgent>();
            baseArtifactOutputRules = GetDefaultBaseArtifactOutputRules();
        }

        [ContextMenu("Reset Base Artifact Output Rules")]
        public void ResetBaseArtifactOutputRules()
        {
            baseArtifactOutputRules = GetDefaultBaseArtifactOutputRules();
            Debug.Log("ArtifactAwareChatGPTService: baseArtifactOutputRules を既定値に戻しました。");
        }

        public override async UniTask<List<ILLMMessage>> MakePromptAsync(
            string userId,
            string inputText,
            Dictionary<string, object> payloads,
            CancellationToken token = default)
        {
            if (!enableArtifactIntentRouting)
            {
                return await base.MakePromptAsync(userId, inputText, payloads, token);
            }

            artifactIntentAgent = artifactIntentAgent ?? GetComponent<ArtifactIntentAgent>();
            if (artifactIntentAgent == null)
            {
                Debug.LogWarning("ArtifactAwareChatGPTService: ArtifactIntentAgent がないため通常動作にフォールバックします。");
                return await base.MakePromptAsync(userId, inputText, payloads, token);
            }

            if (string.IsNullOrWhiteSpace(baseArtifactOutputRules))
            {
                baseArtifactOutputRules = GetDefaultBaseArtifactOutputRules();
            }

            var decision = await artifactIntentAgent.ResolveIntentAsync(inputText, token);
            decision.Normalize();
            LastIntentDecision = decision;

            if (debugIntentRouting)
            {
                Debug.Log(
                    $"ArtifactAwareChatGPTService: intent decision => shouldCreate={decision.ShouldCreateArtifact}, type={decision.ArtifactType}, title={decision.Title}, reason={decision.Reason}");
            }

            var originalSystemMessage = SystemMessageContent;

            try
            {
                SystemMessageContent = BuildMergedSystemMessage(originalSystemMessage, decision);
                return await base.MakePromptAsync(userId, inputText, payloads, token);
            }
            finally
            {
                SystemMessageContent = originalSystemMessage;
            }
        }

        private string BuildMergedSystemMessage(string original, ArtifactIntentDecision decision)
        {
            var sb = new StringBuilder();

            if (!string.IsNullOrWhiteSpace(original))
            {
                sb.AppendLine(original.Trim());
                sb.AppendLine();
            }

            sb.AppendLine(baseArtifactOutputRules.Trim());

            if (decision != null && decision.ShouldCreateArtifact)
            {
                var sanitizedTitle = ArtifactIntentDecision.SanitizeTitle(decision.Title);
                var normalizedType = decision.NormalizedArtifactType;
                var codeLang = ResolveCodeLanguageFromTitle(sanitizedTitle);
                var companionDocumentTitle = BuildCompanionDocumentTitle(sanitizedTitle, normalizedType);

                sb.AppendLine();
                sb.AppendLine("以下は内部分類結果です。ユーザーには明かさず、そのまま従ってください。");
                sb.AppendLine("- 必ず artifact を作成すること");
                sb.AppendLine($"- artifact type は {normalizedType}");
                sb.AppendLine($"- title は {sanitizedTitle}");
                sb.AppendLine("- 会話本文は必ず ARTIFACT ブロックより前に書くこと");
                sb.AppendLine("- 通常の会話本文は短くすること");
                sb.AppendLine("- 文書の場合は、文書で述べたことの短い要約だけを書くこと");
                sb.AppendLine("- コードやHTMLの場合は、コードやHTMLの内容と使い方だけを書くこと");
                sb.AppendLine("- どちらの場合も、本文やコードの内容を先に述べること");
                sb.AppendLine("- 会話本文の後に ARTIFACT ブロックを返すこと");
                sb.AppendLine("- ARTIFACT ブロックの形式は厳密に守ること");
                sb.AppendLine("- 余計な説明を ARTIFACT ブロックの外に長く書かないこと");
                sb.AppendLine("- ユーザーに『内部分類』や『artifact 判定』について言及しないこと");

                if (normalizedType == "document")
                {
                    sb.AppendLine("- document artifact を 1 つ返すこと");
                    sb.AppendLine("- document artifact は Markdown 互換形式で返すこと");
                    sb.AppendLine("- #, ##, ### を使って見出し構造を明確にすること");
                    sb.AppendLine("- 箇条書きが適切なら - を使うこと");
                    sb.AppendLine("- 重要語は **太字** で強調すること");
                    sb.AppendLine("- 比較が有益なら表を使うこと");
                    sb.AppendLine("- 冒頭に短い概要を置くこと");
                    sb.AppendLine("- 後で HTML や Word に変換しやすい整った文書形式にすること");
                    sb.AppendLine();
                    sb.AppendLine("返却形式:");
                    sb.AppendLine($"[ARTIFACT:type=document:title={sanitizedTitle}]");
                    sb.AppendLine("# タイトル");
                    sb.AppendLine("## 概要");
                    sb.AppendLine("...");
                    sb.AppendLine("[/ARTIFACT]");
                }
                else if (normalizedType == "code")
                {
                    sb.AppendLine("- code artifact を最初に 1 つ返すこと");
                    sb.AppendLine("- その後に、使い方をまとめた companion document artifact を必ず 1 つ返すこと");
                    sb.AppendLine("- code artifact には実際に使えるコード本体だけを入れること");
                    sb.AppendLine("- 必要最小限のコメントはよいが、冗長な説明文はコード内に入れないこと");
                    sb.AppendLine("- companion document artifact には、このコードの概要、使い方、実行方法、依存関係、入力と出力、注意点を書くこと");
                    sb.AppendLine("- companion document artifact は Markdown 互換形式にすること");
                    sb.AppendLine("- code artifact を先に、document artifact を後に返すこと");
                    sb.AppendLine("- ARTIFACT ブロックは合計で少なくとも 2 つ返すこと");
                    sb.AppendLine();
                    sb.AppendLine("返却形式:");
                    sb.AppendLine($"[ARTIFACT:type=code:title={sanitizedTitle}:lang={codeLang}]");
                    sb.AppendLine("コード");
                    sb.AppendLine("[/ARTIFACT]");
                    sb.AppendLine();
                    sb.AppendLine($"[ARTIFACT:type=document:title={companionDocumentTitle}]");
                    sb.AppendLine("# 使い方");
                    sb.AppendLine("## 概要");
                    sb.AppendLine("...");
                    sb.AppendLine("## 実行方法");
                    sb.AppendLine("...");
                    sb.AppendLine("## 入力と出力");
                    sb.AppendLine("...");
                    sb.AppendLine("## 注意点");
                    sb.AppendLine("...");
                    sb.AppendLine("[/ARTIFACT]");
                }
                else if (normalizedType == "app")
                {
                    sb.AppendLine("- app artifact を最初に 1 つ返すこと");
                    sb.AppendLine("- その後に、使い方をまとめた companion document artifact を必ず 1 つ返すこと");
                    sb.AppendLine("- app artifact には HTML/CSS/JS を含むアプリ本体だけを入れること");
                    sb.AppendLine("- 可能なら 1 ファイルで完結させること");
                    sb.AppendLine("- companion document artifact には、このアプリの概要、操作方法、保存方法、使い方、拡張方法、制約を書くこと");
                    sb.AppendLine("- companion document artifact は Markdown 互換形式にすること");
                    sb.AppendLine("- app artifact を先に、document artifact を後に返すこと");
                    sb.AppendLine("- ARTIFACT ブロックは合計で少なくとも 2 つ返すこと");
                    sb.AppendLine();
                    sb.AppendLine("返却形式:");
                    sb.AppendLine($"[ARTIFACT:type=app:title={sanitizedTitle}:lang=html]");
                    sb.AppendLine("HTML本文");
                    sb.AppendLine("[/ARTIFACT]");
                    sb.AppendLine();
                    sb.AppendLine($"[ARTIFACT:type=document:title={companionDocumentTitle}]");
                    sb.AppendLine("# 使い方");
                    sb.AppendLine("## 概要");
                    sb.AppendLine("...");
                    sb.AppendLine("## 操作方法");
                    sb.AppendLine("...");
                    sb.AppendLine("## 保存と実行");
                    sb.AppendLine("...");
                    sb.AppendLine("## 拡張方法");
                    sb.AppendLine("...");
                    sb.AppendLine("## 注意点");
                    sb.AppendLine("...");
                    sb.AppendLine("[/ARTIFACT]");
                }
            }
            else
            {
                sb.AppendLine();
                sb.AppendLine("この依頼は通常会話で十分です。不要に ARTIFACT を返さないでください。");
                sb.AppendLine("ただし、ユーザーが明確に成果物を要求している場合は ARTIFACT を返して構いません。");
            }

            return sb.ToString().Trim();
        }

        private string BuildCompanionDocumentTitle(string artifactTitle, string normalizedType)
        {
            if (string.IsNullOrWhiteSpace(artifactTitle))
            {
                return normalizedType switch
                {
                    "code" => "コードの使い方",
                    "app" => "アプリの使い方",
                    _ => "使い方"
                };
            }

            return $"{artifactTitle} 使い方";
        }

        private string ResolveCodeLanguageFromTitle(string title)
        {
            if (string.IsNullOrWhiteSpace(title))
            {
                return "txt";
            }

            var lower = title.Trim().ToLowerInvariant();

            if (lower.EndsWith(".py")) return "python";
            if (lower.EndsWith(".cs")) return "csharp";
            if (lower.EndsWith(".js")) return "javascript";
            if (lower.EndsWith(".ts")) return "typescript";
            if (lower.EndsWith(".java")) return "java";
            if (lower.EndsWith(".cpp")) return "cpp";
            if (lower.EndsWith(".c")) return "c";
            if (lower.EndsWith(".json")) return "json";
            if (lower.EndsWith(".html")) return "html";
            if (lower.EndsWith(".css")) return "css";
            if (lower.EndsWith(".sql")) return "sql";
            if (lower.EndsWith(".sh")) return "bash";

            return "txt";
        }

        private string GetDefaultBaseArtifactOutputRules()
        {
            return
@"会話本文と成果物は分離してください。
- 通常の会話本文は短くしてください。文書の場合は、文書で述べたことの短い要約、コードやHTMLの場合はコードやHTMLの内容と使い方だけを述べてください。どちらも、本文やコードの内容を先に述べるようにしてください。
- 成果物を返すときは、会話本文の後に ARTIFACT ブロックを返してください。
- ARTIFACT ブロックの形式は厳密に守ってください。
- 余計な説明を ARTIFACT ブロックの外に長く書かないでください。

document artifact の規則:
- 単なる平文ではなく、構造化された読みやすい文書として返してください。
- Markdown 互換形式で返してください。
- #, ##, ### を使って見出し構造を明確にしてください。
- 箇条書きが適切なら - を使ってください。
- 重要語は **太字** で強調してください。
- 比較が有益なら表を使ってください。
- 冒頭に短い概要を置いてください。
- 後で HTML や Word に変換しやすい、整った文書形式にしてください。

code artifact の規則:
- code artifact では、実際に使えるコード本体を返してください。
- 必要最小限のコメントはよいですが、冗長な説明文は入れないでください。
- code artifact を返すときは、対応する使い方 document artifact も一緒に返してください。
- 返却順は、code artifact を先、document artifact を後にしてください。

app artifact の規則:
- app artifact では、HTML/CSS/JS を含むアプリ成果物として返してください。
- 必要なら 1 ファイルで完結する形を優先してください。
- app artifact を返すときは、対応する使い方 document artifact も一緒に返してください。
- 返却順は、app artifact を先、document artifact を後にしてください。

形式:
[ARTIFACT:type=document:title=タイトル]
本文
[/ARTIFACT]

[ARTIFACT:type=code:title=main.py:lang=python]
コード
[/ARTIFACT]

[ARTIFACT:type=app:title=index.html:lang=html]
HTML本文
[/ARTIFACT]";
        }

        [ContextMenu("Copy Settings From Sibling ChatGPTService")]
        public void CopySettingsFromSiblingChatGPTService()
        {
            var siblingServices = GetComponents<ChatGPTService>();

            ChatGPTService source = null;
            foreach (var service in siblingServices)
            {
                if (service != null && service != this)
                {
                    source = service;
                    break;
                }
            }

            if (source == null)
            {
                Debug.LogWarning("ArtifactAwareChatGPTService: コピー元の ChatGPTService が見つかりません。");
                return;
            }

            CopyFieldValuesByName(source, this);

            if (artifactIntentAgent == null)
            {
                artifactIntentAgent = GetComponent<ArtifactIntentAgent>();
            }

            if (string.IsNullOrWhiteSpace(baseArtifactOutputRules))
            {
                baseArtifactOutputRules = GetDefaultBaseArtifactOutputRules();
            }

            Debug.Log("ArtifactAwareChatGPTService: sibling ChatGPTService から設定をコピーしました。");
        }

        [ContextMenu("Disable Sibling ChatGPTService")]
        public void DisableSiblingChatGPTService()
        {
            var siblingServices = GetComponents<ChatGPTService>();

            foreach (var service in siblingServices)
            {
                if (service != null && service != this)
                {
                    service.IsEnabled = false;
                    var behaviour = service as Behaviour;
                    if (behaviour != null)
                    {
                        behaviour.enabled = false;
                    }
                }
            }

            IsEnabled = true;
            var thisBehaviour = this as Behaviour;
            if (thisBehaviour != null)
            {
                thisBehaviour.enabled = true;
            }

            Debug.Log("ArtifactAwareChatGPTService: sibling ChatGPTService を無効化しました。");
        }

        private void CopyFieldValuesByName(object source, object destination)
        {
            if (source == null || destination == null)
            {
                return;
            }

            var sourceFields = GetAllInstanceFields(source.GetType());
            var destinationFields = GetAllInstanceFields(destination.GetType());

            foreach (var sourceField in sourceFields)
            {
                foreach (var destinationField in destinationFields)
                {
                    if (destinationField.Name != sourceField.Name)
                    {
                        continue;
                    }

                    if (!destinationField.FieldType.IsAssignableFrom(sourceField.FieldType))
                    {
                        continue;
                    }

                    var value = sourceField.GetValue(source);
                    destinationField.SetValue(destination, value);
                    break;
                }
            }
        }

        private FieldInfo[] GetAllInstanceFields(Type type)
        {
            var fields = new List<FieldInfo>();
            var current = type;

            while (current != null)
            {
                fields.AddRange(current.GetFields(
                    BindingFlags.Instance |
                    BindingFlags.Public |
                    BindingFlags.NonPublic |
                    BindingFlags.DeclaredOnly));
                current = current.BaseType;
            }

            return fields.ToArray();
        }
    }
}
*/

using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using ChatdollKit.LLM;

namespace ChatdollKit.LLM.ChatGPT
{
    public class ArtifactAwareChatGPTService : ChatGPTService
    {
        [Header("Artifact intent routing")]
        [SerializeField] private bool enableArtifactIntentRouting = true;
        [SerializeField] private ArtifactIntentAgent artifactIntentAgent;
        [SerializeField] private bool debugIntentRouting = true;

        [TextArea(10, 30)]
        [SerializeField]
        private string baseArtifactOutputRules = "";

        public ArtifactIntentDecision LastIntentDecision { get; private set; } = ArtifactIntentDecision.None();

        private void Reset()
        {
            artifactIntentAgent = GetComponent<ArtifactIntentAgent>();
            baseArtifactOutputRules = GetDefaultBaseArtifactOutputRules();
        }

        [ContextMenu("Reset Base Artifact Output Rules")]
        public void ResetBaseArtifactOutputRules()
        {
            baseArtifactOutputRules = GetDefaultBaseArtifactOutputRules();
            Debug.Log("ArtifactAwareChatGPTService: baseArtifactOutputRules を既定値に戻しました。");
        }

        public override async UniTask<List<ILLMMessage>> MakePromptAsync(
            string userId,
            string inputText,
            Dictionary<string, object> payloads,
            CancellationToken token = default)
        {
            if (!enableArtifactIntentRouting)
            {
                // ここは base.MakePromptAsync にそのまま流す。
                // StartStreamingAsync は override していないので、
                // 親 ChatGPTService 側の SetWebSearchInfo による
                // 検索ログ / URLログの挙動は維持される。
                return await base.MakePromptAsync(userId, inputText, payloads, token);
            }

            artifactIntentAgent = artifactIntentAgent ?? GetComponent<ArtifactIntentAgent>();
            if (artifactIntentAgent == null)
            {
                Debug.LogWarning("ArtifactAwareChatGPTService: ArtifactIntentAgent がないため通常動作にフォールバックします。");
                return await base.MakePromptAsync(userId, inputText, payloads, token);
            }

            if (string.IsNullOrWhiteSpace(baseArtifactOutputRules))
            {
                baseArtifactOutputRules = GetDefaultBaseArtifactOutputRules();
            }

            var decision = await artifactIntentAgent.ResolveIntentAsync(inputText, token);
            decision.Normalize();
            LastIntentDecision = decision;

            if (debugIntentRouting)
            {
                Debug.Log(
                    $"ArtifactAwareChatGPTService: intent decision => shouldCreate={decision.ShouldCreateArtifact}, type={decision.ArtifactType}, normalizedType={decision.NormalizedArtifactType}, title={decision.Title}, reason={decision.Reason}");
            }

            var originalSystemMessage = SystemMessageContent;

            try
            {
                SystemMessageContent = BuildMergedSystemMessage(originalSystemMessage, decision);
                return await base.MakePromptAsync(userId, inputText, payloads, token);
            }
            finally
            {
                SystemMessageContent = originalSystemMessage;
            }
        }

        private string BuildMergedSystemMessage(string original, ArtifactIntentDecision decision)
        {
            var sb = new StringBuilder();

            if (!string.IsNullOrWhiteSpace(original))
            {
                sb.AppendLine(original.Trim());
                sb.AppendLine();
            }

            sb.AppendLine(baseArtifactOutputRules.Trim());

            if (decision != null && decision.ShouldCreateArtifact)
            {
                var sanitizedTitle = ArtifactIntentDecision.SanitizeTitle(decision.Title);
                var normalizedType = decision.NormalizedArtifactType;
                var codeLang = ResolveCodeLanguageFromTitle(sanitizedTitle);
                var companionDocumentTitle = BuildCompanionDocumentTitle(sanitizedTitle, normalizedType);

                sb.AppendLine();
                sb.AppendLine("以下は内部分類結果です。ユーザーには明かさず、そのまま従ってください。");
                sb.AppendLine("- 必ず artifact を作成すること");
                sb.AppendLine($"- artifact type は {normalizedType}");
                sb.AppendLine($"- title は {sanitizedTitle}");
                sb.AppendLine("- 会話本文は必ず ARTIFACT ブロックより前に書くこと");
                sb.AppendLine("- 通常の会話本文は短くすること");
                sb.AppendLine("- 文書の場合は、文書で述べたことの短い要約だけを書くこと");
                sb.AppendLine("- コードやHTMLの場合は、コードやHTMLの内容と使い方だけを書くこと");
                sb.AppendLine("- 会話本文の後に ARTIFACT ブロックを返すこと");
                sb.AppendLine("- ARTIFACT ブロックの形式は厳密に守ること");
                sb.AppendLine("- 余計な説明を ARTIFACT ブロックの外に長く書かないこと");
                sb.AppendLine("- ユーザーに『内部分類』や『artifact 判定』について言及しないこと");

                if (normalizedType == "document")
                {
                    sb.AppendLine("- document artifact を 1 つ返すこと");
                    sb.AppendLine("- document artifact は Markdown 互換形式で返すこと");
                    sb.AppendLine("- #, ##, ### を使って見出し構造を明確にすること");
                    sb.AppendLine("- 箇条書きが適切なら - を使うこと");
                    sb.AppendLine("- 重要語は **太字** で強調すること");
                    sb.AppendLine("- 比較が有益なら表を使うこと");
                    sb.AppendLine("- 冒頭に短い概要を置くこと");
                    sb.AppendLine("- 後で HTML や Word に変換しやすい整った文書形式にすること");
                    sb.AppendLine();
                    sb.AppendLine("返却形式:");
                    sb.AppendLine($"[ARTIFACT:type=document:title={sanitizedTitle}]");
                    sb.AppendLine("# タイトル");
                    sb.AppendLine("## 概要");
                    sb.AppendLine("...");
                    sb.AppendLine("[/ARTIFACT]");
                }
                else if (normalizedType == "code")
                {
                    sb.AppendLine("- code artifact を最初に 1 つ返すこと");
                    sb.AppendLine("- その後に、使い方をまとめた companion document artifact を必ず 1 つ返すこと");
                    sb.AppendLine("- code artifact には実際に使えるコード本体だけを入れること");
                    sb.AppendLine("- 必要最小限のコメントはよいが、冗長な説明文はコード内に入れないこと");
                    sb.AppendLine("- companion document artifact には、このコードの概要、使い方、実行方法、依存関係、入力と出力、注意点を書くこと");
                    sb.AppendLine("- companion document artifact は Markdown 互換形式にすること");
                    sb.AppendLine("- code artifact を先に、document artifact を後に返すこと");
                    sb.AppendLine("- ARTIFACT ブロックは合計で少なくとも 2 つ返すこと");
                    sb.AppendLine();
                    sb.AppendLine("返却形式:");
                    sb.AppendLine($"[ARTIFACT:type=code:title={sanitizedTitle}:lang={codeLang}]");
                    sb.AppendLine("コード");
                    sb.AppendLine("[/ARTIFACT]");
                    sb.AppendLine();
                    sb.AppendLine($"[ARTIFACT:type=document:title={companionDocumentTitle}]");
                    sb.AppendLine("# 使い方");
                    sb.AppendLine("## 概要");
                    sb.AppendLine("...");
                    sb.AppendLine("## 実行方法");
                    sb.AppendLine("...");
                    sb.AppendLine("## 入力と出力");
                    sb.AppendLine("...");
                    sb.AppendLine("## 注意点");
                    sb.AppendLine("...");
                    sb.AppendLine("[/ARTIFACT]");
                }
                else if (normalizedType == "app")
                {
                    sb.AppendLine("- app artifact を最初に 1 つ返すこと");
                    sb.AppendLine("- その後に、使い方をまとめた companion document artifact を必ず 1 つ返すこと");
                    sb.AppendLine("- app artifact には HTML/CSS/JS を含むアプリ本体だけを入れること");
                    sb.AppendLine("- 可能なら 1 ファイルで完結させること");
                    sb.AppendLine("- companion document artifact には、このアプリの概要、操作方法、保存方法、使い方、拡張方法、制約を書くこと");
                    sb.AppendLine("- companion document artifact は Markdown 互換形式にすること");
                    sb.AppendLine("- app artifact を先に、document artifact を後に返すこと");
                    sb.AppendLine("- ARTIFACT ブロックは合計で少なくとも 2 つ返すこと");
                    sb.AppendLine();
                    sb.AppendLine("返却形式:");
                    sb.AppendLine($"[ARTIFACT:type=app:title={sanitizedTitle}:lang=html]");
                    sb.AppendLine("HTML本文");
                    sb.AppendLine("[/ARTIFACT]");
                    sb.AppendLine();
                    sb.AppendLine($"[ARTIFACT:type=document:title={companionDocumentTitle}]");
                    sb.AppendLine("# 使い方");
                    sb.AppendLine("## 概要");
                    sb.AppendLine("...");
                    sb.AppendLine("## 操作方法");
                    sb.AppendLine("...");
                    sb.AppendLine("## 保存と実行");
                    sb.AppendLine("...");
                    sb.AppendLine("## 拡張方法");
                    sb.AppendLine("...");
                    sb.AppendLine("## 注意点");
                    sb.AppendLine("...");
                    sb.AppendLine("[/ARTIFACT]");
                }
            }
            else
            {
                sb.AppendLine();
                sb.AppendLine("この依頼は通常会話で十分です。不要に ARTIFACT を返さないでください。");
                sb.AppendLine("ただし、ユーザーが明確に成果物を要求している場合は ARTIFACT を返して構いません。");
            }

            return sb.ToString().Trim();
        }

        private string BuildCompanionDocumentTitle(string artifactTitle, string normalizedType)
        {
            if (string.IsNullOrWhiteSpace(artifactTitle))
            {
                return normalizedType switch
                {
                    "code" => "コードの使い方",
                    "app" => "アプリの使い方",
                    _ => "使い方"
                };
            }

            return $"{artifactTitle} 使い方";
        }

        private string ResolveCodeLanguageFromTitle(string title)
        {
            if (string.IsNullOrWhiteSpace(title))
            {
                return "txt";
            }

            var lower = title.Trim().ToLowerInvariant();

            if (lower.EndsWith(".py")) return "python";
            if (lower.EndsWith(".cs")) return "csharp";
            if (lower.EndsWith(".js")) return "javascript";
            if (lower.EndsWith(".ts")) return "typescript";
            if (lower.EndsWith(".java")) return "java";
            if (lower.EndsWith(".cpp")) return "cpp";
            if (lower.EndsWith(".c")) return "c";
            if (lower.EndsWith(".json")) return "json";
            if (lower.EndsWith(".html")) return "html";
            if (lower.EndsWith(".css")) return "css";
            if (lower.EndsWith(".sql")) return "sql";
            if (lower.EndsWith(".sh")) return "bash";

            return "txt";
        }

        private string GetDefaultBaseArtifactOutputRules()
        {
            return
@"会話本文と成果物は分離してください。
- 通常の会話本文は短くしてください。文書の場合は、文書で述べたことの短い要約、コードやHTMLの場合はコードやHTMLの内容と使い方だけを述べてください。
- 成果物を返すときは、会話本文の後に ARTIFACT ブロックを返してください。
- ARTIFACT ブロックの形式は厳密に守ってください。
- 余計な説明を ARTIFACT ブロックの外に長く書かないでください。

document artifact の規則:
- 単なる平文ではなく、構造化された読みやすい文書として返してください。
- Markdown 互換形式で返してください。
- #, ##, ### を使って見出し構造を明確にしてください。
- 箇条書きが適切なら - を使ってください。
- 重要語は **太字** で強調してください。
- 比較が有益なら表を使ってください。
- 冒頭に短い概要を置いてください。
- 後で HTML や Word に変換しやすい、整った文書形式にしてください。

code artifact の規則:
- code artifact では、実際に使えるコード本体を返してください。
- 必要最小限のコメントはよいですが、冗長な説明文は入れないでください。
- code artifact を返すときは、対応する使い方 document artifact も一緒に返してください。
- 返却順は、code artifact を先、document artifact を後にしてください。

app artifact の規則:
- app artifact では、HTML/CSS/JS を含むアプリ成果物として返してください。
- 必要なら 1 ファイルで完結する形を優先してください。
- app artifact を返すときは、対応する使い方 document artifact も一緒に返してください。
- 返却順は、app artifact を先、document artifact を後にしてください。

形式:
[ARTIFACT:type=document:title=タイトル]
本文
[/ARTIFACT]

[ARTIFACT:type=code:title=main.py:lang=python]
コード
[/ARTIFACT]

[ARTIFACT:type=app:title=index.html:lang=html]
HTML本文
[/ARTIFACT]";
        }

        [ContextMenu("Copy Settings From Sibling ChatGPTService")]
        public void CopySettingsFromSiblingChatGPTService()
        {
            var siblingServices = GetComponents<ChatGPTService>();

            ChatGPTService source = null;
            foreach (var service in siblingServices)
            {
                if (service != null && service != this)
                {
                    source = service;
                    break;
                }
            }

            if (source == null)
            {
                Debug.LogWarning("ArtifactAwareChatGPTService: コピー元の ChatGPTService が見つかりません。");
                return;
            }

            CopyFieldValuesByName(source, this);

            if (artifactIntentAgent == null)
            {
                artifactIntentAgent = GetComponent<ArtifactIntentAgent>();
            }

            if (string.IsNullOrWhiteSpace(baseArtifactOutputRules))
            {
                baseArtifactOutputRules = GetDefaultBaseArtifactOutputRules();
            }

            Debug.Log("ArtifactAwareChatGPTService: sibling ChatGPTService から設定をコピーしました。");
        }

        [ContextMenu("Disable Sibling ChatGPTService")]
        public void DisableSiblingChatGPTService()
        {
            var siblingServices = GetComponents<ChatGPTService>();

            foreach (var service in siblingServices)
            {
                if (service != null && service != this)
                {
                    service.IsEnabled = false;
                    var behaviour = service as Behaviour;
                    if (behaviour != null)
                    {
                        behaviour.enabled = false;
                    }
                }
            }

            IsEnabled = true;
            var thisBehaviour = this as Behaviour;
            if (thisBehaviour != null)
            {
                thisBehaviour.enabled = true;
            }

            Debug.Log("ArtifactAwareChatGPTService: sibling ChatGPTService を無効化しました。");
        }

        private void CopyFieldValuesByName(object source, object destination)
        {
            if (source == null || destination == null)
            {
                return;
            }

            var sourceFields = GetAllInstanceFields(source.GetType());
            var destinationFields = GetAllInstanceFields(destination.GetType());

            foreach (var sourceField in sourceFields)
            {
                foreach (var destinationField in destinationFields)
                {
                    if (destinationField.Name != sourceField.Name)
                    {
                        continue;
                    }

                    if (!destinationField.FieldType.IsAssignableFrom(sourceField.FieldType))
                    {
                        continue;
                    }

                    var value = sourceField.GetValue(source);
                    destinationField.SetValue(destination, value);
                    break;
                }
            }
        }

        private FieldInfo[] GetAllInstanceFields(Type type)
        {
            var fields = new List<FieldInfo>();
            var current = type;

            while (current != null)
            {
                fields.AddRange(current.GetFields(
                    BindingFlags.Instance |
                    BindingFlags.Public |
                    BindingFlags.NonPublic |
                    BindingFlags.DeclaredOnly));
                current = current.BaseType;
            }

            return fields.ToArray();
        }
    }
}