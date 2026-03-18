/*
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using UnityEngine;
using UnityEngine.Audio;
using Cysharp.Threading.Tasks;
using ChatdollKit.Dialog;
using ChatdollKit.LLM;
using ChatdollKit.LLM.ChatGPT;
using ChatdollKit.Model;
using ChatdollKit.SpeechListener;
using ChatdollKit.SpeechSynthesizer;

namespace ChatdollKit
{
    public class AIAvatar : MonoBehaviour
    {
        public static string VERSION = "0.8.16";

        [Header("Avatar lifecycle settings")]
        [SerializeField]
        private float conversationTimeout = 10.0f;
        [SerializeField]
        private float idleTimeout = 60.0f;
        private float modeTimer = 60.0f;
        public enum AvatarMode
        {
            Disabled,
            Sleep,
            Idle,
            Conversation,
        }
        public AvatarMode Mode { get; private set; } = AvatarMode.Idle;
        private AvatarMode previousMode = AvatarMode.Idle;

        [Header("SpeechListener settings")]
        public float VoiceRecognitionThresholdDB = -50.0f;
        public float VoiceRecognitionRaisedThresholdDB = -15.0f;

        [SerializeField]
        private float conversationSilenceDurationThreshold = 0.4f;
        [SerializeField]
        private float conversationMinRecordingDuration = 0.3f;
        [SerializeField]
        private float conversationMaxRecordingDuration = 10.0f;
        [SerializeField]
        private float idleSilenceDurationThreshold = 0.3f;
        [SerializeField]
        private float idleMinRecordingDuration = 0.2f;
        [SerializeField]
        private float idleMaxRecordingDuration = 3.0f;
        [SerializeField]
        private bool showMessageWindowOnWake = true;

        public enum MicrophoneMuteStrategy
        {
            None,
            Threshold,
            Mute,
            StopDevice,
            StopListener
        }
        public MicrophoneMuteStrategy MicrophoneMuteBy = MicrophoneMuteStrategy.Mute;

        [Header("Conversation settings")]
        public bool StopResponseOnBargeIn = true;
        public List<WordWithAllowance> WakeWords;
        public List<string> CancelWords;
        public List<WordWithAllowance> InterruptWords;
        public List<string> IgnoreWords = new List<string>() { "。", "、", "？", "！" };
        public int WakeLength;
        public string BackgroundRequestPrefix = "$";
        private AudioMixer characterAudioMixer;
        [SerializeField]
        private string characterVolumeParameter = "CharacterVolume";
        [SerializeField]
        private float maxCharacterVolumeDb = 0.0f;
        public float MaxCharacterVolumeDb
        {
            get { return maxCharacterVolumeDb; }
            set { SetCharacterMaxVolumeDb(value); }
        }
        private bool isCharacterMuted;
        public bool IsCharacterMuted
        {
            get { return isCharacterMuted; }
            set { MuteCharacter(value); }
        }

        [Header("Display timing settings")]
        [SerializeField]
        private int responseDisplayHoldMs = 1000;

        [Header("Work animation settings")]
        [SerializeField]
        private bool enableWorkAnimations = true;
        [SerializeField]
        private string searchingAnimationName = "search";
        [SerializeField]
        private string readingAnimationName = "read";
        [SerializeField]
        private string writingAnimationName = "write";
        [SerializeField]
        private string typingAnimationName = "typing";
        [SerializeField]
        private string drawingAnimationName = "drawing";
        [SerializeField]
        private string errorAnimationName = "error";
        [SerializeField]
        private float workAnimationHoldSeconds = 2.5f;
        [SerializeField]
        private float workAnimationRefreshIntervalSeconds = 0.75f;

        [Header("ChatdollKit components")]
        public ModelController ModelController;
        public DialogProcessor DialogProcessor;
        public LLMContentProcessor LLMContentProcessor;
        public IMicrophoneManager MicrophoneManager;
        public ISpeechListener SpeechListener;
        public MessageWindowBase UserMessageWindow;
        public MessageWindowBase CharacterMessageWindow;
        public AgentActivityLogPresenter ActivityLogPresenter;

        [Header("Error")]
        [SerializeField]
        private string ErrorVoice;
        [SerializeField]
        private string ErrorFace;
        [SerializeField]
        private string ErrorAnimationParamKey;
        [SerializeField]
        private int ErrorAnimationParamValue;

        private DialogProcessor.DialogStatus previousDialogStatus = DialogProcessor.DialogStatus.Idling;
        public Func<Dictionary<string, object>> GetPayloads { get; set; }
        public Func<string, UniTask> OnWakeAsync { get; set; }
        public List<ProcessingPresentation> ProcessingPresentations = new List<ProcessingPresentation>();

        private Action<string> activityLogSearchHandler;
        private Action<string> activityLogUrlHandler;
        private Action<string> activityLogSummaryHandler;

        private enum WorkAnimationState
        {
            None,
            Searching,
            Reading,
            Writing,
            Typing,
            Drawing,
            Error,
        }

        private WorkAnimationState activeWorkAnimationState = WorkAnimationState.None;
        private float activeWorkAnimationExpiresAt = 0.0f;

        private void Awake()
        {
            // Get ChatdollKit components
            MicrophoneManager = MicrophoneManager ?? gameObject.GetComponent<IMicrophoneManager>();
            ModelController = ModelController ?? gameObject.GetComponent<ModelController>();
            DialogProcessor = DialogProcessor ?? gameObject.GetComponent<DialogProcessor>();
            LLMContentProcessor = LLMContentProcessor ?? gameObject.GetComponent<LLMContentProcessor>();
            ActivityLogPresenter = ActivityLogPresenter ?? gameObject.GetComponent<AgentActivityLogPresenter>();
            TrySubscribeActivityLogPresenter();

            if (LLMContentProcessor != null)
            {
                LLMContentProcessor.HandleActivityLog = (type, content) =>
                {
                    var label = type switch
                    {
                        "plan" => "計画",
                        "search_query" => "検索語",
                        "open_url" => "URL",
                        "summary" => "整理",
                        _ => "作業"
                    };

                    ActivityLogPresenter?.AppendLog($"{label}: {content}");

                    if (type == "search_query")
                    {
                        ActivityLogPresenter?.SetStatus("検索条件を整理しています");
                    }
                    else if (type == "open_url")
                    {
                        ActivityLogPresenter?.SetStatus("ページを確認しています");
                    }
                    else if (type == "summary")
                    {
                        ActivityLogPresenter?.SetStatus("回答を整理しています");
                    }
                    else
                    {
                        ActivityLogPresenter?.SetStatus("作業中");
                    }
                };
            }

            // Setup MicrophoneManager
            MicrophoneManager.SetNoiseGateThresholdDb(VoiceRecognitionThresholdDB);

            // Setup ModelController
            ModelController.SpeechController.OnSayStart = async (voice, token) =>
            {
                ActivityLogPresenter?.SetStatus("話しています");
                if (!string.IsNullOrWhiteSpace(voice.Text))
                {
                    ActivityLogPresenter?.AppendLog($"発話: {voice.Text}");
                }
                if (!string.IsNullOrEmpty(voice.Text))
                {
                    if (CharacterMessageWindow != null)
                    {
                        if (voice.PreGap > 0)
                        {
                            await UniTask.Delay((int)(voice.PreGap * 1000), cancellationToken: token);
                        }
                        _ = CharacterMessageWindow.ShowMessageAsync(voice.Text, token);
                    }
                }
            };

            // 文ごとには消さない
            ModelController.SpeechController.OnSayEnd = () =>
            {
                ActivityLogPresenter?.SetStatus("応答待機中");
            };

            // Setup DialogProcessor
            var neutralFaceRequest = new List<FaceExpression>() { new FaceExpression("Neutral") };
            DialogProcessor.OnRequestRecievedAsync = async (text, payloads, token) =>
            {
                ActivityLogPresenter?.SetStatus("入力を受け取りました");
                ActivityLogPresenter?.AppendLog($"ユーザー入力: {text}");

                // 新しいリクエスト開始時に前回の吹き出しが残っていたら消す
                CharacterMessageWindow?.Hide();

                // Control microphone at first before AI's speech
                if (MicrophoneMuteBy == MicrophoneMuteStrategy.StopDevice)
                {
                    MicrophoneManager.StopMicrophone();
                }
                else if (MicrophoneMuteBy == MicrophoneMuteStrategy.StopListener)
                {
                    SpeechListener.StopListening();
                }
                else if (MicrophoneMuteBy == MicrophoneMuteStrategy.Mute)
                {
                    MicrophoneManager.MuteMicrophone(true);
                }
                else if (MicrophoneMuteBy == MicrophoneMuteStrategy.Threshold)
                {
                    MicrophoneManager.SetNoiseGateThresholdDb(VoiceRecognitionRaisedThresholdDB);
                }

                // Presentation
                if (ProcessingPresentations.Count > 0)
                {
                    var animAndFace = ProcessingPresentations[UnityEngine.Random.Range(0, ProcessingPresentations.Count)];
                    ModelController.StopIdling();
                    ModelController.Animate(animAndFace.Animations);
                    ModelController.FaceController.SetFace(animAndFace.Faces);
                }

                // Show user message
                if (UserMessageWindow != null && !string.IsNullOrEmpty(text))
                {
                    if (!showMessageWindowOnWake && payloads != null && payloads.ContainsKey("IsWakeword") && (bool)payloads["IsWakeword"])
                    {
                        // Don't show message window on wakeword
                    }
                    else if (text.StartsWith(BackgroundRequestPrefix))
                    {
                        // Don't show message window when text starts with BackgroundRequestPrefix (default: $)
                    }
                    else
                    {
                        await UserMessageWindow.ShowMessageAsync(text, token);
                    }
                }

                // Restore face to neutral
                ModelController.FaceController.SetFace(neutralFaceRequest);
            };

            DialogProcessor.OnBeforeProcessContentStreamAsync = async (llmSession, token) =>
            {
                ActivityLogPresenter?.SetStatus("応答を解析しています");
                ActivityLogPresenter?.AppendLog("ストリーム解析を開始しました");
                TriggerWorkAnimationForArtifactIntent();
                await UniTask.CompletedTask;
            };

            DialogProcessor.OnResponseShownAsync = async (text, payloads, llmSession, token) =>
            {
                ActivityLogPresenter?.SetStatus("応答表示が完了しました");
                ActivityLogPresenter?.AppendLog("応答の表示を完了しました");
                await UniTask.CompletedTask;
            };

#pragma warning disable CS1998
            DialogProcessor.OnEndAsync = async (endConversation, token) =>
            {
                ActivityLogPresenter?.SetStatus("待機中");
                ActivityLogPresenter?.AppendLog("対話処理が終了しました");

                // 返答全体が終わったあと、少しだけ表示を残す
                if (responseDisplayHoldMs > 0)
                {
                    await UniTask.Delay(responseDisplayHoldMs, cancellationToken: token);
                }

                // その後で吹き出しを消す
                CharacterMessageWindow?.Hide();

                // Control microphone after response / error shown
                if (MicrophoneMuteBy == MicrophoneMuteStrategy.StopDevice)
                {
                    MicrophoneManager.StartMicrophone();
                }
                else if (MicrophoneMuteBy == MicrophoneMuteStrategy.StopListener)
                {
                    SpeechListener.StartListening();
                }
                else if (MicrophoneMuteBy == MicrophoneMuteStrategy.Mute)
                {
                    MicrophoneManager.MuteMicrophone(false);
                }
                else if (MicrophoneMuteBy == MicrophoneMuteStrategy.Threshold)
                {
                    MicrophoneManager.SetNoiseGateThresholdDb(VoiceRecognitionThresholdDB);
                }

                if (endConversation)
                {
                    // Change to idle mode immediately
                    Mode = AvatarMode.Idle;
                    modeTimer = idleTimeout;

                    if (!token.IsCancellationRequested)
                    {
                        // NOTE: Cancel is triggered not only when just canceled but when invoked another chat session
                        // Restart idling animation and reset face expression
                        ClearWorkAnimationState(startIdling: true);
                    }
                }
            };

            DialogProcessor.OnStopAsync = async (forSuccessiveDialog) =>
            {
                // Stop speaking immediately
                ModelController.SpeechController.StopSpeech();

                // 停止時は吹き出しを消す
                CharacterMessageWindow?.Hide();

                // Start idling only when no successive dialogs are allocated
                if (!forSuccessiveDialog)
                {
                    ClearWorkAnimationState(startIdling: true);
                }
            };
#pragma warning restore CS1998

            DialogProcessor.OnErrorAsync = async (text, payloads, ex, token) =>
            {
                ActivityLogPresenter?.SetStatus("エラー");
                ActivityLogPresenter?.AppendLog($"エラー: {ex.Message}");
                TryPlayErrorWorkAnimation();
                await OnErrorAsyncDefault(text, payloads, ex, token);
            };

            // Setup LLM ContentProcessor
            LLMContentProcessor.HandleSplittedText = (contentItem) =>
            {
                // Convert to AnimatedVoiceRequest
                var avreq = ModelController.ToAnimatedVoiceRequest(contentItem.Text, contentItem.Language);
                avreq.StartIdlingOnEnd = contentItem.IsFirstItem;
                if (contentItem.IsFirstItem)
                {
                    if (avreq.AnimatedVoices[0].Faces.Count == 0)
                    {
                        // Reset face expression at the beginning of animated voice
                        avreq.AddFace("Neutral");
                    }
                }
                contentItem.Data = avreq;
            };

#pragma warning disable CS1998
            LLMContentProcessor.ProcessContentItemAsync = async (contentItem, token) =>
            {
                if (contentItem.Data is AnimatedVoiceRequest avreq)
                {
                    // Prefetch the voice from TTS service
                    foreach (var av in avreq.AnimatedVoices)
                    {
                        foreach (var v in av.Voices)
                        {
                            if (v.Text.Trim() == string.Empty) continue;

                            ModelController.SpeechController.PrefetchVoices(new List<Voice>() { new Voice(
                                v.Text, 0.0f, 0.0f, v.TTSConfig, true, string.Empty
                            )}, token);
                        }
                    }
                }
            };
#pragma warning restore CS1998

            LLMContentProcessor.ShowContentItemAsync = async (contentItem, cancellationToken) =>
            {
                if (contentItem.Data is AnimatedVoiceRequest avreq)
                {
                    await ModelController.AnimatedSay(avreq, cancellationToken);
                }
            };

            // Setup SpeechListener
            foreach (var speechListener in gameObject.GetComponents<ISpeechListener>())
            {
                if (speechListener.IsEnabled)
                {
                    Debug.Log($"SpeechListener: {speechListener.GetType().Name}");
                    SpeechListener = speechListener;
                    SpeechListener.OnRecognized = OnSpeechListenerRecognized;
                    SpeechListener.OnBargeIn = OnBargeIn;
                    SpeechListener.ChangeSessionConfig(
                        silenceDurationThreshold: idleSilenceDurationThreshold,
                        minRecordingDuration: idleMinRecordingDuration,
                        maxRecordingDuration: idleMaxRecordingDuration
                    );
                    break;
                }
            }
            if (SpeechListener == null)
            {
                Debug.LogWarning("Enabled SpeechListener not found.");
            }

            // Setup SpeechSynthesizer
            foreach (var speechSynthesizer in gameObject.GetComponents<ISpeechSynthesizer>())
            {
                if (speechSynthesizer.IsEnabled)
                {
                    Debug.Log($"SpeechSynthesizer: {speechSynthesizer.GetType().Name}");
                    ModelController.SpeechController.SpeechSynthesizerFunc = speechSynthesizer.GetAudioClipAsync;
                    break;
                }
            }
            if (ModelController.SpeechController.SpeechSynthesizerFunc == null)
            {
                Debug.LogWarning("Enabled SpeechSynthesizer not found.");
            }

            // Character speech volume
            if (ModelController.SpeechController.AudioSource.outputAudioMixerGroup != null)
            {
                characterAudioMixer = ModelController.SpeechController.AudioSource.outputAudioMixerGroup.audioMixer;
            }
        }

        private void Start()
        {
            if (characterAudioMixer != null)
            {
                characterAudioMixer.SetFloat(characterVolumeParameter, maxCharacterVolumeDb);
            }
        }

        private void Update()
        {
            UpdateMode();
            UpdateContinuousWorkAnimation();

            // User message window (Listening...)
            if (DialogProcessor.Status == DialogProcessor.DialogStatus.Idling)
            {
                if (Mode == AvatarMode.Conversation)
                {
                    if (DialogProcessor.Status != previousDialogStatus)
                    {
                        UserMessageWindow?.Show("Listening...");
                    }
                }
                else
                {
                    if (Mode != previousMode)
                    {
                        UserMessageWindow?.Hide();
                    }
                }
            }

            // Speech listener config
            if (Mode != previousMode)
            {
                if (Mode == AvatarMode.Conversation)
                {
                    SpeechListener.ChangeSessionConfig(
                        silenceDurationThreshold: conversationSilenceDurationThreshold,
                        minRecordingDuration: conversationMinRecordingDuration,
                        maxRecordingDuration: conversationMaxRecordingDuration
                    );
                }
                else
                {
                    SpeechListener.ChangeSessionConfig(
                        silenceDurationThreshold: idleSilenceDurationThreshold,
                        minRecordingDuration: idleMinRecordingDuration,
                        maxRecordingDuration: idleMaxRecordingDuration
                    );
                }
            }

            previousDialogStatus = DialogProcessor.Status;
            previousMode = Mode;
        }

        private void UpdateMode()
        {
            if (DialogProcessor.Status != DialogProcessor.DialogStatus.Idling
                && DialogProcessor.Status != DialogProcessor.DialogStatus.Error)
            {
                Mode = AvatarMode.Conversation;
                modeTimer = conversationTimeout;
                return;
            }

            if (Mode == AvatarMode.Sleep)
            {
                return;
            }

            modeTimer -= Time.deltaTime;
            if (modeTimer > 0)
            {
                return;
            }

            if (Mode == AvatarMode.Conversation)
            {
                Mode = AvatarMode.Idle;
                modeTimer = idleTimeout;
            }
            else if (Mode == AvatarMode.Idle)
            {
                Mode = AvatarMode.Sleep;
                modeTimer = 0.0f;
            }
        }

        private void MuteCharacter(bool mute)
        {
            if (characterAudioMixer == null) return;
            characterAudioMixer.SetFloat(characterVolumeParameter, mute ? -80.0f : maxCharacterVolumeDb);
            isCharacterMuted = mute;
        }

        private void SetCharacterMaxVolumeDb(float volumeDb)
        {
            if (characterAudioMixer == null) return;
            maxCharacterVolumeDb = Mathf.Clamp(volumeDb, -80.0f, 0.0f);
            if (!isCharacterMuted)
            {
                characterAudioMixer.SetFloat(characterVolumeParameter, maxCharacterVolumeDb);
            }
        }

        private string ExtractWakeWord(string text)
        {
            var textLower = text.ToLower();
            foreach (var iw in IgnoreWords)
            {
                textLower = textLower.Replace(iw.ToLower(), string.Empty);
            }

            foreach (var ww in WakeWords)
            {
                var wwText = ww.Text.ToLower();
                if (textLower.Contains(wwText))
                {
                    var prefix = textLower.Substring(0, textLower.IndexOf(wwText));
                    var suffix = textLower.Substring(textLower.IndexOf(wwText) + wwText.Length);

                    if (prefix.Length <= ww.PrefixAllowance && suffix.Length <= ww.SuffixAllowance)
                    {
                        return text;
                    }
                }
            }

            if (WakeLength > 0)
            {
                if (textLower.Length >= WakeLength)
                {
                    return text;
                }
            }

            return string.Empty;
        }

        private string ExtractCancelWord(string text)
        {
            var textLower = text.ToLower().Trim();
            foreach (var iw in IgnoreWords)
            {
                textLower = textLower.Replace(iw.ToLower(), string.Empty);
            }

            foreach (var cw in CancelWords)
            {
                if (textLower == cw.ToLower())
                {
                    return cw;
                }
            }

            return string.Empty;
        }

        private string ExtractInterruptWord(string text)
        {
            var textLower = text.ToLower();
            foreach (var iw in IgnoreWords)
            {
                textLower = textLower.Replace(iw.ToLower(), string.Empty);
            }

            foreach (var w in InterruptWords)
            {
                var itrwText = w.Text.ToLower();
                if (textLower.Contains(itrwText))
                {
                    var prefix = textLower.Substring(0, textLower.IndexOf(itrwText));
                    var suffix = textLower.Substring(textLower.IndexOf(itrwText) + itrwText.Length);

                    if (prefix.Length <= w.PrefixAllowance && suffix.Length <= w.SuffixAllowance)
                    {
                        return text;
                    }
                }
            }

            return string.Empty;
        }

        public void Chat(string text = null, Dictionary<string, object> payloads = null)
        {
            if (string.IsNullOrEmpty(text.Trim()))
            {
                if (WakeWords.Count > 0)
                {
                    text = WakeWords[0].Text;
                }
                else
                {
                    Debug.LogWarning("Can't start chat without request text");
                    return;
                }
            }

            _ = DialogProcessor.StartDialogAsync(text, payloads);
        }

        public void StopChat(bool continueDialog = false)
        {
            _ = StopChatAsync(continueDialog);
        }

        private void OnDestroy()
        {
            TryUnsubscribeActivityLogPresenter();
        }

        private string currentWorkAnimationName;

        private void TrySubscribeActivityLogPresenter()
        {
            if (ActivityLogPresenter == null)
            {
                return;
            }

            activityLogSearchHandler = _ => MarkWorkAnimationState(WorkAnimationState.Searching);
            activityLogUrlHandler = _ => MarkWorkAnimationState(WorkAnimationState.Reading);
            activityLogSummaryHandler = _ => MarkWorkAnimationState(WorkAnimationState.Reading);

            AddActionStringHandler(ActivityLogPresenter, "OnSearchLogged", activityLogSearchHandler);
            AddActionStringHandler(ActivityLogPresenter, "OnUrlLogged", activityLogUrlHandler);
            AddActionStringHandler(ActivityLogPresenter, "OnSummaryLogged", activityLogSummaryHandler);
        }

        private void TryUnsubscribeActivityLogPresenter()
        {
            if (ActivityLogPresenter == null)
            {
                return;
            }

            if (activityLogSearchHandler != null)
            {
                RemoveActionStringHandler(ActivityLogPresenter, "OnSearchLogged", activityLogSearchHandler);
            }

            if (activityLogUrlHandler != null)
            {
                RemoveActionStringHandler(ActivityLogPresenter, "OnUrlLogged", activityLogUrlHandler);
            }

            if (activityLogSummaryHandler != null)
            {
                RemoveActionStringHandler(ActivityLogPresenter, "OnSummaryLogged", activityLogSummaryHandler);
            }
        }

        private void AddActionStringHandler(object target, string memberName, Action<string> handler)
        {
            var targetType = target.GetType();

            var eventInfo = targetType.GetEvent(memberName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (eventInfo != null)
            {
                eventInfo.AddEventHandler(target, handler);
                return;
            }

            var fieldInfo = targetType.GetField(memberName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (fieldInfo != null && typeof(Action<string>).IsAssignableFrom(fieldInfo.FieldType))
            {
                var existing = fieldInfo.GetValue(target) as Action<string>;
                fieldInfo.SetValue(target, existing + handler);
            }
        }

        private void RemoveActionStringHandler(object target, string memberName, Action<string> handler)
        {
            var targetType = target.GetType();

            var eventInfo = targetType.GetEvent(memberName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (eventInfo != null)
            {
                eventInfo.RemoveEventHandler(target, handler);
                return;
            }

            var fieldInfo = targetType.GetField(memberName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (fieldInfo != null && typeof(Action<string>).IsAssignableFrom(fieldInfo.FieldType))
            {
                var existing = fieldInfo.GetValue(target) as Action<string>;
                fieldInfo.SetValue(target, existing - handler);
            }
        }

        private void TriggerWorkAnimationForArtifactIntent()
        {
            var artifactType = GetArtifactIntentTypeSafely();
            if (string.IsNullOrEmpty(artifactType))
            {
                return;
            }

            if (artifactType == "document")
            {
                MarkWorkAnimationState(WorkAnimationState.Writing);
            }
            else if (artifactType == "code")
            {
                MarkWorkAnimationState(WorkAnimationState.Typing);
            }
            else if (artifactType == "app")
            {
                MarkWorkAnimationState(WorkAnimationState.Drawing);
            }
        }

        private string GetArtifactIntentTypeSafely()
        {
            var llmService = DialogProcessor?.LLMService;
            if (llmService == null)
            {
                return null;
            }

            var llmType = llmService.GetType();
            if (llmType.Name != "ArtifactAwareChatGPTService")
            {
                return null;
            }

            var lastIntentDecisionProperty = llmType.GetProperty("LastIntentDecision", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (lastIntentDecisionProperty == null)
            {
                return null;
            }

            var decision = lastIntentDecisionProperty.GetValue(llmService);
            if (decision == null)
            {
                return null;
            }

            var normalizedArtifactTypeProperty = decision.GetType().GetProperty("NormalizedArtifactType", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (normalizedArtifactTypeProperty == null)
            {
                return null;
            }

            return normalizedArtifactTypeProperty.GetValue(decision) as string;
        }

        private void MarkWorkAnimationState(WorkAnimationState state)
        {
            if (!enableWorkAnimations)
            {
                return;
            }

            activeWorkAnimationExpiresAt = Time.realtimeSinceStartup + Mathf.Max(0.1f, workAnimationHoldSeconds);

            if (activeWorkAnimationState != state)
            {
                activeWorkAnimationState = state;
                EnsureCurrentWorkAnimationPlaying(forceReplay: true);
            }
            else if (string.IsNullOrEmpty(currentWorkAnimationName))
            {
                EnsureCurrentWorkAnimationPlaying(forceReplay: true);
            }
        }

        private void UpdateContinuousWorkAnimation()
        {
            if (!enableWorkAnimations || ModelController == null)
            {
                return;
            }

            if (activeWorkAnimationState == WorkAnimationState.None)
            {
                return;
            }

            if (Time.realtimeSinceStartup > activeWorkAnimationExpiresAt)
            {
                ClearWorkAnimationState(startIdling: true);
                return;
            }

        }

        private void EnsureCurrentWorkAnimationPlaying(bool forceReplay)
        {
            var animationName = GetAnimationNameForState(activeWorkAnimationState);
            if (string.IsNullOrWhiteSpace(animationName))
            {
                return;
            }

            var needsReplay = forceReplay || currentWorkAnimationName != animationName;
            if (!needsReplay)
            {
                return;
            }

            PlayWorkAnimation(animationName, allowSameAnimationRefresh: forceReplay);
        }

        private string GetAnimationNameForState(WorkAnimationState state)
        {
            switch (state)
            {
                case WorkAnimationState.Searching:
                    return searchingAnimationName;
                case WorkAnimationState.Reading:
                    return readingAnimationName;
                case WorkAnimationState.Writing:
                    return writingAnimationName;
                case WorkAnimationState.Typing:
                    return typingAnimationName;
                case WorkAnimationState.Drawing:
                    return drawingAnimationName;
                case WorkAnimationState.Error:
                    return errorAnimationName;
                default:
                    return null;
            }
        }

        private void PlayWorkAnimation(string animationName, bool allowSameAnimationRefresh = false)
        {
            if (!enableWorkAnimations || string.IsNullOrWhiteSpace(animationName) || ModelController == null)
            {
                return;
            }

            if (!ModelController.IsAnimationRegistered(animationName))
            {
                return;
            }

            if (!allowSameAnimationRefresh && currentWorkAnimationName == animationName)
            {
                return;
            }

            ModelController.StopIdling();
            ModelController.Animate(new List<Model.Animation>
            {
                ModelController.GetRegisteredAnimation(animationName)
            });
            currentWorkAnimationName = animationName;
        }

        private void TryPlayErrorWorkAnimation()
        {
            if (string.IsNullOrWhiteSpace(errorAnimationName))
            {
                return;
            }

            activeWorkAnimationState = WorkAnimationState.Error;
            activeWorkAnimationExpiresAt = Time.realtimeSinceStartup + Mathf.Max(0.1f, workAnimationHoldSeconds);
            EnsureCurrentWorkAnimationPlaying(forceReplay: true);
        }

        private void ClearWorkAnimationState(bool startIdling = false)
        {
            activeWorkAnimationState = WorkAnimationState.None;
            activeWorkAnimationExpiresAt = 0.0f;
            currentWorkAnimationName = null;

            if (startIdling && ModelController != null)
            {
                ModelController.StartIdling(true);
            }
        }

        private void ResetCurrentWorkAnimation()
        {
            ClearWorkAnimationState();
        }

        public async UniTask StopChatAsync(bool continueDialog = false)
        {
            if (continueDialog)
            {
                // Just stop current AI's turn
                await DialogProcessor.StopDialog();
            }
            else
            {
                // Stop AI's turn and wait for idling status
                await DialogProcessor.StopDialog(waitForIdling: true);
                // Change AvatarMode to Idle not to show user message window
                Mode = AvatarMode.Idle;
                modeTimer = idleTimeout;
            }
        }

        public void AddProcessingPresentaion(List<Model.Animation> animations, List<FaceExpression> faces)
        {
            ProcessingPresentations.Add(new ProcessingPresentation()
            {
                Animations = animations,
                Faces = faces
            });
        }

        private async UniTask OnErrorAsyncDefault(string text, Dictionary<string, object> payloads, Exception ex, CancellationToken token)
        {
            var errorAnimatedVoiceRequest = new AnimatedVoiceRequest();

            if (!string.IsNullOrEmpty(ErrorVoice))
            {
                errorAnimatedVoiceRequest.AddVoice(ErrorVoice);
            }
            if (!string.IsNullOrEmpty(ErrorFace))
            {
                errorAnimatedVoiceRequest.AddFace(ErrorFace, 5.0f);
            }
            if (!string.IsNullOrEmpty(ErrorAnimationParamKey))
            {
                errorAnimatedVoiceRequest.AddAnimation(ErrorAnimationParamKey, ErrorAnimationParamValue, 5.0f);
            }

            await ModelController.AnimatedSay(errorAnimatedVoiceRequest, token);
        }

        private async UniTask OnSpeechListenerRecognized(string text)
        {
            if (string.IsNullOrEmpty(text) || Mode == AvatarMode.Disabled) return;

            // Cancel Word
            if (!string.IsNullOrEmpty(ExtractCancelWord(text)))
            {
                await StopChatAsync();
            }

            // Interrupt Word
            else if (!string.IsNullOrEmpty(ExtractInterruptWord(text)))
            {
                await StopChatAsync(continueDialog: true);
            }

            // Conversation request (Priority is higher than wake word)
            else if (Mode >= AvatarMode.Conversation)
            {
                _ = DialogProcessor.StartDialogAsync(text, payloads: GetPayloads?.Invoke());
            }

            // Wake Word
            else if (!string.IsNullOrEmpty(ExtractWakeWord(text)))
            {
                if (OnWakeAsync != null)
                {
                    await OnWakeAsync(text);
                }
                var payloads = GetPayloads?.Invoke();
                if (payloads == null || payloads.Count == 0)
                {
                    payloads = new Dictionary<string, object>();
                }
                payloads["IsWakeword"] = true;
                _ = DialogProcessor.StartDialogAsync(text, payloads: payloads);
            }
        }

        private void OnBargeIn()
        {
            if (!StopResponseOnBargeIn) return;

            if (Mode >= AvatarMode.Conversation && DialogProcessor.Status == DialogProcessor.DialogStatus.Responding)
            {
                _ = StopChatAsync(continueDialog: true);
            }
        }

        public void ChangeSpeechListener(ISpeechListener speechListener)
        {
            SpeechListener.StopListening();
            SpeechListener = speechListener;
            SpeechListener.OnRecognized = OnSpeechListenerRecognized;
            SpeechListener.OnBargeIn = OnBargeIn;
        }

        public class ProcessingPresentation
        {
            public List<Model.Animation> Animations { get; set; } = new List<Model.Animation>();
            public List<FaceExpression> Faces { get; set; }
        }

        [Serializable]
        public class WordWithAllowance
        {
            public string Text;
            public int PrefixAllowance = 4;
            public int SuffixAllowance = 4;
        }
    }
}
*/

/*
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using UnityEngine;
using UnityEngine.Audio;
using Cysharp.Threading.Tasks;
using ChatdollKit.Dialog;
using ChatdollKit.LLM;
using ChatdollKit.Model;
using ChatdollKit.SpeechListener;
using ChatdollKit.SpeechSynthesizer;

namespace ChatdollKit
{
    public class AIAvatar : MonoBehaviour
    {
        public static string VERSION = "0.8.16";

        [Header("Avatar lifecycle settings")]
        [SerializeField] private float conversationTimeout = 10.0f;
        [SerializeField] private float idleTimeout = 60.0f;
        private float modeTimer = 60.0f;

        public enum AvatarMode
        {
            Disabled,
            Sleep,
            Idle,
            Conversation,
        }

        public AvatarMode Mode { get; private set; } = AvatarMode.Idle;
        private AvatarMode previousMode = AvatarMode.Idle;

        [Header("SpeechListener settings")]
        public float VoiceRecognitionThresholdDB = -50.0f;
        public float VoiceRecognitionRaisedThresholdDB = -15.0f;

        [SerializeField] private float conversationSilenceDurationThreshold = 0.4f;
        [SerializeField] private float conversationMinRecordingDuration = 0.3f;
        [SerializeField] private float conversationMaxRecordingDuration = 10.0f;
        [SerializeField] private float idleSilenceDurationThreshold = 0.3f;
        [SerializeField] private float idleMinRecordingDuration = 0.2f;
        [SerializeField] private float idleMaxRecordingDuration = 3.0f;
        [SerializeField] private bool showMessageWindowOnWake = true;

        public enum MicrophoneMuteStrategy
        {
            None,
            Threshold,
            Mute,
            StopDevice,
            StopListener
        }

        public MicrophoneMuteStrategy MicrophoneMuteBy = MicrophoneMuteStrategy.Mute;

        [Header("Conversation settings")]
        public bool StopResponseOnBargeIn = true;
        public List<WordWithAllowance> WakeWords;
        public List<string> CancelWords;
        public List<WordWithAllowance> InterruptWords;
        public List<string> IgnoreWords = new List<string>() { "。", "、", "？", "！" };
        public int WakeLength;
        public string BackgroundRequestPrefix = "$";

        private AudioMixer characterAudioMixer;
        [SerializeField] private string characterVolumeParameter = "CharacterVolume";
        [SerializeField] private float maxCharacterVolumeDb = 0.0f;

        public float MaxCharacterVolumeDb
        {
            get => maxCharacterVolumeDb;
            set => SetCharacterMaxVolumeDb(value);
        }

        private bool isCharacterMuted;
        public bool IsCharacterMuted
        {
            get => isCharacterMuted;
            set => MuteCharacter(value);
        }

        [Header("Display timing settings")]
        [SerializeField] private int responseDisplayHoldMs = 1000;

        [Header("Work animation settings")]
        [SerializeField] private bool enableWorkAnimations = true;
        [SerializeField] private string searchingAnimationName = "search";
        [SerializeField] private string readingAnimationName = "reading";
        [SerializeField] private string writingAnimationName = "writing";
        [SerializeField] private string typingAnimationName = "typing";
        [SerializeField] private string drawingAnimationName = "drawing";
        [SerializeField] private string errorAnimationName = "error";
        [SerializeField] private bool allowTemporaryReadingDuringArtifactProduction = true;
        [SerializeField] private bool prioritizeArtifactProductionOverPageReading = true;
        [SerializeField] private bool keepWorkAnimationOnDialogEnd = true;

        [Header("ChatdollKit components")]
        public ModelController ModelController;
        public DialogProcessor DialogProcessor;
        public LLMContentProcessor LLMContentProcessor;
        public IMicrophoneManager MicrophoneManager;
        public ISpeechListener SpeechListener;
        public MessageWindowBase UserMessageWindow;
        public MessageWindowBase CharacterMessageWindow;
        public AgentActivityLogPresenter ActivityLogPresenter;

        [Header("Error")]
        [SerializeField] private string ErrorVoice;
        [SerializeField] private string ErrorFace;
        [SerializeField] private string ErrorAnimationParamKey;
        [SerializeField] private int ErrorAnimationParamValue;

        private DialogProcessor.DialogStatus previousDialogStatus = DialogProcessor.DialogStatus.Idling;
        public Func<Dictionary<string, object>> GetPayloads { get; set; }
        public Func<string, UniTask> OnWakeAsync { get; set; }
        public List<ProcessingPresentation> ProcessingPresentations = new List<ProcessingPresentation>();

        private Action<string> activityLogSearchHandler;
        private Action<string> activityLogUrlHandler;
        private Action<string> activityLogSummaryHandler;
        private Action<string> activityLogWritingHandler;
        private Action<string> activityLogTypingHandler;
        private Action<string> activityLogDrawingHandler;

        private enum WorkAnimationState
        {
            None,
            Searching,
            Reading,
            Writing,
            Typing,
            Drawing,
            Error,
        }

        private WorkAnimationState activeWorkAnimationState = WorkAnimationState.None;
        private string currentWorkAnimationName;
        private string currentArtifactType;
        private object currentStreamingSession;
        private string activeStreamArtifactType;

        private void Awake()
        {
            MicrophoneManager = MicrophoneManager ?? gameObject.GetComponent<IMicrophoneManager>();
            ModelController = ModelController ?? gameObject.GetComponent<ModelController>();
            DialogProcessor = DialogProcessor ?? gameObject.GetComponent<DialogProcessor>();
            LLMContentProcessor = LLMContentProcessor ?? gameObject.GetComponent<LLMContentProcessor>();
            ActivityLogPresenter = ActivityLogPresenter ?? gameObject.GetComponent<AgentActivityLogPresenter>();

            TrySubscribeActivityLogPresenter();

            if (LLMContentProcessor != null)
            {
                LLMContentProcessor.HandleActivityLog = (type, content) =>
                {
                    HandleActivityLog(type, content);
                };
            }

            MicrophoneManager.SetNoiseGateThresholdDb(VoiceRecognitionThresholdDB);

            ModelController.SpeechController.OnSayStart = async (voice, token) =>
            {
                if (!string.IsNullOrWhiteSpace(voice.Text))
                {
                    ActivityLogPresenter?.AppendLog($"発話: {voice.Text}");
                }

                UpdateArtifactProductionStateFromStream();
                if (!IsArtifactProductionActive())
                {
                    ActivityLogPresenter?.SetStatus("話しています");
                }

                if (!string.IsNullOrEmpty(voice.Text) && CharacterMessageWindow != null)
                {
                    if (voice.PreGap > 0)
                    {
                        await UniTask.Delay((int)(voice.PreGap * 1000), cancellationToken: token);
                    }
                    _ = CharacterMessageWindow.ShowMessageAsync(voice.Text, token);
                }
            };

            ModelController.SpeechController.OnSayEnd = () =>
            {
                UpdateArtifactProductionStateFromStream();
                if (!IsArtifactProductionActive())
                {
                    ActivityLogPresenter?.SetStatus("応答待機中");
                }
            };

            var neutralFaceRequest = new List<FaceExpression>() { new FaceExpression("Neutral") };
            DialogProcessor.OnRequestRecievedAsync = async (text, payloads, token) =>
            {
                ActivityLogPresenter?.SetStatus("入力を受け取りました");
                ActivityLogPresenter?.AppendLog($"ユーザー入力: {text}");

                currentArtifactType = null;
                currentStreamingSession = null;
                activeStreamArtifactType = null;
                ResetCurrentWorkAnimation();
                CharacterMessageWindow?.Hide();

                if (MicrophoneMuteBy == MicrophoneMuteStrategy.StopDevice)
                {
                    MicrophoneManager.StopMicrophone();
                }
                else if (MicrophoneMuteBy == MicrophoneMuteStrategy.StopListener)
                {
                    SpeechListener.StopListening();
                }
                else if (MicrophoneMuteBy == MicrophoneMuteStrategy.Mute)
                {
                    MicrophoneManager.MuteMicrophone(true);
                }
                else if (MicrophoneMuteBy == MicrophoneMuteStrategy.Threshold)
                {
                    MicrophoneManager.SetNoiseGateThresholdDb(VoiceRecognitionRaisedThresholdDB);
                }

                if (ProcessingPresentations.Count > 0)
                {
                    var animAndFace = ProcessingPresentations[UnityEngine.Random.Range(0, ProcessingPresentations.Count)];
                    ModelController.StopIdling();
                    ModelController.Animate(animAndFace.Animations);
                    ModelController.FaceController.SetFace(animAndFace.Faces);
                }

                if (UserMessageWindow != null && !string.IsNullOrEmpty(text))
                {
                    if (!showMessageWindowOnWake && payloads != null && payloads.ContainsKey("IsWakeword") && (bool)payloads["IsWakeword"])
                    {
                    }
                    else if (text.StartsWith(BackgroundRequestPrefix))
                    {
                    }
                    else
                    {
                        await UserMessageWindow.ShowMessageAsync(text, token);
                    }
                }

                ModelController.FaceController.SetFace(neutralFaceRequest);
            };

            DialogProcessor.OnBeforeProcessContentStreamAsync = async (llmSession, token) =>
            {
                ActivityLogPresenter?.SetStatus("応答を解析しています");
                ActivityLogPresenter?.AppendLog("ストリーム解析を開始しました");
                currentStreamingSession = llmSession;
                activeStreamArtifactType = null;
                TriggerWorkAnimationForArtifactIntent();
                await UniTask.CompletedTask;
            };

            DialogProcessor.OnResponseShownAsync = async (text, payloads, llmSession, token) =>
            {
                currentStreamingSession = llmSession;
                UpdateArtifactProductionStateFromStream();
                ActivityLogPresenter?.AppendLog("応答の表示を完了しました");
                if (!IsArtifactProductionActive())
                {
                    ActivityLogPresenter?.SetStatus("応答表示が完了しました");
                }
                await UniTask.CompletedTask;
            };

#pragma warning disable CS1998
            DialogProcessor.OnEndAsync = async (endConversation, token) =>
            {
                currentStreamingSession = null;
                activeStreamArtifactType = null;
                ActivityLogPresenter?.SetStatus("待機中");
                ActivityLogPresenter?.AppendLog("対話処理が終了しました");

                if (responseDisplayHoldMs > 0)
                {
                    await UniTask.Delay(responseDisplayHoldMs, cancellationToken: token);
                }

                CharacterMessageWindow?.Hide();

                if (MicrophoneMuteBy == MicrophoneMuteStrategy.StopDevice)
                {
                    MicrophoneManager.StartMicrophone();
                }
                else if (MicrophoneMuteBy == MicrophoneMuteStrategy.StopListener)
                {
                    SpeechListener.StartListening();
                }
                else if (MicrophoneMuteBy == MicrophoneMuteStrategy.Mute)
                {
                    MicrophoneManager.MuteMicrophone(false);
                }
                else if (MicrophoneMuteBy == MicrophoneMuteStrategy.Threshold)
                {
                    MicrophoneManager.SetNoiseGateThresholdDb(VoiceRecognitionThresholdDB);
                }

                if (endConversation)
                {
                    Mode = AvatarMode.Idle;
                    modeTimer = idleTimeout;

                    if (!token.IsCancellationRequested)
                    {
                        if (ShouldKeepWorkAnimationAfterDialogLifecycle())
                        {
                            EnsureArtifactProductionAnimationPriority();
                            EnsureActiveWorkAnimationStillPlaying();
                        }
                        else
                        {
                            currentArtifactType = null;
                            ClearWorkAnimationState(startIdling: true);
                        }
                    }
                }
            };

            DialogProcessor.OnStopAsync = async (forSuccessiveDialog) =>
            {
                ModelController.SpeechController.StopSpeech();
                CharacterMessageWindow?.Hide();

                if (!forSuccessiveDialog)
                {
                    if (ShouldKeepWorkAnimationAfterDialogLifecycle())
                    {
                        EnsureArtifactProductionAnimationPriority();
                        EnsureActiveWorkAnimationStillPlaying();
                    }
                    else
                    {
                        currentArtifactType = null;
                        ClearWorkAnimationState(startIdling: true);
                    }
                }
            };
#pragma warning restore CS1998

            DialogProcessor.OnErrorAsync = async (text, payloads, ex, token) =>
            {
                currentStreamingSession = null;
                activeStreamArtifactType = null;
                ActivityLogPresenter?.SetStatus("エラー");
                ActivityLogPresenter?.AppendLog($"エラー: {ex.Message}");
                TryPlayErrorWorkAnimation();
                await OnErrorAsyncDefault(text, payloads, ex, token);
            };

            LLMContentProcessor.HandleSplittedText = (contentItem) =>
            {
                var avreq = ModelController.ToAnimatedVoiceRequest(contentItem.Text, contentItem.Language);
                avreq.StartIdlingOnEnd = contentItem.IsFirstItem;
                if (contentItem.IsFirstItem && avreq.AnimatedVoices[0].Faces.Count == 0)
                {
                    avreq.AddFace("Neutral");
                }
                contentItem.Data = avreq;
            };

#pragma warning disable CS1998
            LLMContentProcessor.ProcessContentItemAsync = async (contentItem, token) =>
            {
                if (contentItem.Data is AnimatedVoiceRequest avreq)
                {
                    foreach (var av in avreq.AnimatedVoices)
                    {
                        foreach (var v in av.Voices)
                        {
                            if (v.Text.Trim() == string.Empty) continue;
                            ModelController.SpeechController.PrefetchVoices(new List<Voice>()
                            {
                                new Voice(v.Text, 0.0f, 0.0f, v.TTSConfig, true, string.Empty)
                            }, token);
                        }
                    }
                }
            };
#pragma warning restore CS1998

            LLMContentProcessor.ShowContentItemAsync = async (contentItem, cancellationToken) =>
            {
                if (contentItem.Data is AnimatedVoiceRequest avreq)
                {
                    await ModelController.AnimatedSay(avreq, cancellationToken);
                }
            };

            foreach (var speechListener in gameObject.GetComponents<ISpeechListener>())
            {
                if (speechListener.IsEnabled)
                {
                    Debug.Log($"SpeechListener: {speechListener.GetType().Name}");
                    SpeechListener = speechListener;
                    SpeechListener.OnRecognized = OnSpeechListenerRecognized;
                    SpeechListener.OnBargeIn = OnBargeIn;
                    SpeechListener.ChangeSessionConfig(
                        silenceDurationThreshold: idleSilenceDurationThreshold,
                        minRecordingDuration: idleMinRecordingDuration,
                        maxRecordingDuration: idleMaxRecordingDuration
                    );
                    break;
                }
            }
            if (SpeechListener == null)
            {
                Debug.LogWarning("Enabled SpeechListener not found.");
            }

            foreach (var speechSynthesizer in gameObject.GetComponents<ISpeechSynthesizer>())
            {
                if (speechSynthesizer.IsEnabled)
                {
                    Debug.Log($"SpeechSynthesizer: {speechSynthesizer.GetType().Name}");
                    ModelController.SpeechController.SpeechSynthesizerFunc = speechSynthesizer.GetAudioClipAsync;
                    break;
                }
            }
            if (ModelController.SpeechController.SpeechSynthesizerFunc == null)
            {
                Debug.LogWarning("Enabled SpeechSynthesizer not found.");
            }

            if (ModelController.SpeechController.AudioSource.outputAudioMixerGroup != null)
            {
                characterAudioMixer = ModelController.SpeechController.AudioSource.outputAudioMixerGroup.audioMixer;
            }
        }

        private void Start()
        {
            if (characterAudioMixer != null)
            {
                characterAudioMixer.SetFloat(characterVolumeParameter, maxCharacterVolumeDb);
            }
        }

        private void Update()
        {
            UpdateMode();
            UpdateArtifactProductionStateFromStream();
            EnsureArtifactProductionAnimationPriority();
            EnsureActiveWorkAnimationStillPlaying();

            if (DialogProcessor.Status == DialogProcessor.DialogStatus.Idling)
            {
                if (Mode == AvatarMode.Conversation)
                {
                    if (DialogProcessor.Status != previousDialogStatus)
                    {
                        UserMessageWindow?.Show("Listening...");
                    }
                }
                else
                {
                    if (Mode != previousMode)
                    {
                        UserMessageWindow?.Hide();
                    }
                }
            }

            if (Mode != previousMode)
            {
                if (Mode == AvatarMode.Conversation)
                {
                    SpeechListener.ChangeSessionConfig(
                        silenceDurationThreshold: conversationSilenceDurationThreshold,
                        minRecordingDuration: conversationMinRecordingDuration,
                        maxRecordingDuration: conversationMaxRecordingDuration
                    );
                }
                else
                {
                    SpeechListener.ChangeSessionConfig(
                        silenceDurationThreshold: idleSilenceDurationThreshold,
                        minRecordingDuration: idleMinRecordingDuration,
                        maxRecordingDuration: idleMaxRecordingDuration
                    );
                }
            }

            previousDialogStatus = DialogProcessor.Status;
            previousMode = Mode;
        }

        private void HandleActivityLog(string type, string content)
        {
            if (ActivityLogPresenter == null)
            {
                return;
            }

            switch (type)
            {
                case "search_query":
                    if (!IsArtifactProductionActive() || !prioritizeArtifactProductionOverPageReading)
                    {
                        ActivityLogPresenter.AppendSearchLog(content);
                    }
                    break;
                case "open_url":
                    if (!IsArtifactProductionActive() || allowTemporaryReadingDuringArtifactProduction || !prioritizeArtifactProductionOverPageReading)
                    {
                        ActivityLogPresenter.AppendUrlLog(content);
                    }
                    break;
                case "summary":
                    if (!IsArtifactProductionActive())
                    {
                        ActivityLogPresenter.AppendSummaryLog(content);
                    }
                    break;
                case "plan":
                    ActivityLogPresenter.AppendLog($"計画: {content}");
                    if (!IsArtifactProductionActive())
                    {
                        ActivityLogPresenter.SetStatus("作業中");
                    }
                    break;
                default:
                    ActivityLogPresenter.AppendLog($"作業: {content}");
                    if (!IsArtifactProductionActive())
                    {
                        ActivityLogPresenter.SetStatus("作業中");
                    }
                    break;
            }
        }

        private void UpdateMode()
        {
            if (DialogProcessor.Status != DialogProcessor.DialogStatus.Idling &&
                DialogProcessor.Status != DialogProcessor.DialogStatus.Error)
            {
                Mode = AvatarMode.Conversation;
                modeTimer = conversationTimeout;
                return;
            }

            if (Mode == AvatarMode.Sleep)
            {
                return;
            }

            modeTimer -= Time.deltaTime;
            if (modeTimer > 0)
            {
                return;
            }

            if (Mode == AvatarMode.Conversation)
            {
                Mode = AvatarMode.Idle;
                modeTimer = idleTimeout;
            }
            else if (Mode == AvatarMode.Idle)
            {
                Mode = AvatarMode.Sleep;
                modeTimer = 0.0f;
            }
        }

        private void MuteCharacter(bool mute)
        {
            if (characterAudioMixer == null) return;
            characterAudioMixer.SetFloat(characterVolumeParameter, mute ? -80.0f : maxCharacterVolumeDb);
            isCharacterMuted = mute;
        }

        private void SetCharacterMaxVolumeDb(float volumeDb)
        {
            if (characterAudioMixer == null) return;
            maxCharacterVolumeDb = Mathf.Clamp(volumeDb, -80.0f, 0.0f);
            if (!isCharacterMuted)
            {
                characterAudioMixer.SetFloat(characterVolumeParameter, maxCharacterVolumeDb);
            }
        }

        private string ExtractWakeWord(string text)
        {
            var textLower = text.ToLower();
            foreach (var iw in IgnoreWords)
            {
                textLower = textLower.Replace(iw.ToLower(), string.Empty);
            }

            foreach (var ww in WakeWords)
            {
                var wwText = ww.Text.ToLower();
                if (textLower.Contains(wwText))
                {
                    var prefix = textLower.Substring(0, textLower.IndexOf(wwText));
                    var suffix = textLower.Substring(textLower.IndexOf(wwText) + wwText.Length);

                    if (prefix.Length <= ww.PrefixAllowance && suffix.Length <= ww.SuffixAllowance)
                    {
                        return text;
                    }
                }
            }

            if (WakeLength > 0 && textLower.Length >= WakeLength)
            {
                return text;
            }

            return string.Empty;
        }

        private string ExtractCancelWord(string text)
        {
            var textLower = text.ToLower().Trim();
            foreach (var iw in IgnoreWords)
            {
                textLower = textLower.Replace(iw.ToLower(), string.Empty);
            }

            foreach (var cw in CancelWords)
            {
                if (textLower == cw.ToLower())
                {
                    return cw;
                }
            }

            return string.Empty;
        }

        private string ExtractInterruptWord(string text)
        {
            var textLower = text.ToLower();
            foreach (var iw in IgnoreWords)
            {
                textLower = textLower.Replace(iw.ToLower(), string.Empty);
            }

            foreach (var w in InterruptWords)
            {
                var itrwText = w.Text.ToLower();
                if (textLower.Contains(itrwText))
                {
                    var prefix = textLower.Substring(0, textLower.IndexOf(itrwText));
                    var suffix = textLower.Substring(textLower.IndexOf(itrwText) + itrwText.Length);

                    if (prefix.Length <= w.PrefixAllowance && suffix.Length <= w.SuffixAllowance)
                    {
                        return text;
                    }
                }
            }

            return string.Empty;
        }

        public void Chat(string text = null, Dictionary<string, object> payloads = null)
        {
            if (string.IsNullOrEmpty(text?.Trim()))
            {
                if (WakeWords.Count > 0)
                {
                    text = WakeWords[0].Text;
                }
                else
                {
                    Debug.LogWarning("Can't start chat without request text");
                    return;
                }
            }

            _ = DialogProcessor.StartDialogAsync(text, payloads);
        }

        public void StopChat(bool continueDialog = false)
        {
            _ = StopChatAsync(continueDialog);
        }

        private void OnDestroy()
        {
            TryUnsubscribeActivityLogPresenter();
        }

        private void TrySubscribeActivityLogPresenter()
        {
            if (ActivityLogPresenter == null)
            {
                return;
            }

            activityLogSearchHandler = _ =>
            {
                if (!IsArtifactProductionActive() || !prioritizeArtifactProductionOverPageReading)
                {
                    SetWorkAnimationState(WorkAnimationState.Searching);
                }
            };
            activityLogUrlHandler = _ =>
            {
                if (!IsArtifactProductionActive())
                {
                    SetWorkAnimationState(WorkAnimationState.Reading);
                }
                else if (allowTemporaryReadingDuringArtifactProduction)
                {
                    SetWorkAnimationState(WorkAnimationState.Reading, forceReplay: true);
                }
            };
            activityLogSummaryHandler = _ =>
            {
                if (!IsArtifactProductionActive()) SetWorkAnimationState(WorkAnimationState.Reading);
            };
            activityLogWritingHandler = _ => SetWorkAnimationState(WorkAnimationState.Writing);
            activityLogTypingHandler = _ => SetWorkAnimationState(WorkAnimationState.Typing);
            activityLogDrawingHandler = _ => SetWorkAnimationState(WorkAnimationState.Drawing);

            AddActionStringHandler(ActivityLogPresenter, "OnSearchLogged", activityLogSearchHandler);
            AddActionStringHandler(ActivityLogPresenter, "OnUrlLogged", activityLogUrlHandler);
            AddActionStringHandler(ActivityLogPresenter, "OnSummaryLogged", activityLogSummaryHandler);
            AddActionStringHandler(ActivityLogPresenter, "OnWritingLogged", activityLogWritingHandler);
            AddActionStringHandler(ActivityLogPresenter, "OnTypingLogged", activityLogTypingHandler);
            AddActionStringHandler(ActivityLogPresenter, "OnDrawingLogged", activityLogDrawingHandler);
        }

        private void TryUnsubscribeActivityLogPresenter()
        {
            if (ActivityLogPresenter == null)
            {
                return;
            }

            if (activityLogSearchHandler != null) RemoveActionStringHandler(ActivityLogPresenter, "OnSearchLogged", activityLogSearchHandler);
            if (activityLogUrlHandler != null) RemoveActionStringHandler(ActivityLogPresenter, "OnUrlLogged", activityLogUrlHandler);
            if (activityLogSummaryHandler != null) RemoveActionStringHandler(ActivityLogPresenter, "OnSummaryLogged", activityLogSummaryHandler);
            if (activityLogWritingHandler != null) RemoveActionStringHandler(ActivityLogPresenter, "OnWritingLogged", activityLogWritingHandler);
            if (activityLogTypingHandler != null) RemoveActionStringHandler(ActivityLogPresenter, "OnTypingLogged", activityLogTypingHandler);
            if (activityLogDrawingHandler != null) RemoveActionStringHandler(ActivityLogPresenter, "OnDrawingLogged", activityLogDrawingHandler);
        }

        private void AddActionStringHandler(object target, string memberName, Action<string> handler)
        {
            var targetType = target.GetType();
            var eventInfo = targetType.GetEvent(memberName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (eventInfo != null)
            {
                eventInfo.AddEventHandler(target, handler);
                return;
            }

            var fieldInfo = targetType.GetField(memberName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (fieldInfo != null && typeof(Action<string>).IsAssignableFrom(fieldInfo.FieldType))
            {
                var existing = fieldInfo.GetValue(target) as Action<string>;
                fieldInfo.SetValue(target, existing + handler);
            }
        }

        private void RemoveActionStringHandler(object target, string memberName, Action<string> handler)
        {
            var targetType = target.GetType();
            var eventInfo = targetType.GetEvent(memberName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (eventInfo != null)
            {
                eventInfo.RemoveEventHandler(target, handler);
                return;
            }

            var fieldInfo = targetType.GetField(memberName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (fieldInfo != null && typeof(Action<string>).IsAssignableFrom(fieldInfo.FieldType))
            {
                var existing = fieldInfo.GetValue(target) as Action<string>;
                fieldInfo.SetValue(target, existing - handler);
            }
        }

        private void TriggerWorkAnimationForArtifactIntent()
        {
            currentArtifactType = GetArtifactIntentTypeSafely();
        }

        private void UpdateArtifactProductionStateFromStream()
        {
            if (currentStreamingSession == null)
            {
                return;
            }

            var buffer = GetStreamingBufferText(currentStreamingSession);
            if (string.IsNullOrWhiteSpace(buffer))
            {
                return;
            }

            var detectedArtifactType = DetectOpenArtifactTypeFromBuffer(buffer);
            if (detectedArtifactType == activeStreamArtifactType)
            {
                return;
            }

            activeStreamArtifactType = detectedArtifactType;

            if (string.IsNullOrEmpty(activeStreamArtifactType))
            {
                return;
            }

            PublishArtifactProductionState(activeStreamArtifactType);
            if (prioritizeArtifactProductionOverPageReading)
            {
                ForceArtifactProductionAnimationState(activeStreamArtifactType);
            }
        }

        private string GetStreamingBufferText(object session)
        {
            if (session == null)
            {
                return null;
            }

            var sessionType = session.GetType();

            var currentStreamBufferProperty = sessionType.GetProperty("CurrentStreamBuffer", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (currentStreamBufferProperty != null)
            {
                var currentStreamBuffer = currentStreamBufferProperty.GetValue(session) as string;
                if (!string.IsNullOrWhiteSpace(currentStreamBuffer))
                {
                    return currentStreamBuffer;
                }
            }

            var streamBufferProperty = sessionType.GetProperty("StreamBuffer", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (streamBufferProperty != null)
            {
                return streamBufferProperty.GetValue(session) as string;
            }

            return null;
        }

        private string DetectOpenArtifactTypeFromBuffer(string buffer)
        {
            if (string.IsNullOrWhiteSpace(buffer))
            {
                return null;
            }

            const string openDocument = "[ARTIFACT:type=document";
            const string openCode = "[ARTIFACT:type=code";
            const string openApp = "[ARTIFACT:type=app";
            const string closeArtifact = "[/ARTIFACT]";

            var stack = new Stack<string>();
            var index = 0;
            while (index < buffer.Length)
            {
                var nextDocument = buffer.IndexOf(openDocument, index, StringComparison.OrdinalIgnoreCase);
                var nextCode = buffer.IndexOf(openCode, index, StringComparison.OrdinalIgnoreCase);
                var nextApp = buffer.IndexOf(openApp, index, StringComparison.OrdinalIgnoreCase);
                var nextClose = buffer.IndexOf(closeArtifact, index, StringComparison.OrdinalIgnoreCase);

                var nextIndex = int.MaxValue;
                var nextType = (string)null;

                if (nextDocument >= 0 && nextDocument < nextIndex)
                {
                    nextIndex = nextDocument;
                    nextType = "document";
                }

                if (nextCode >= 0 && nextCode < nextIndex)
                {
                    nextIndex = nextCode;
                    nextType = "code";
                }

                if (nextApp >= 0 && nextApp < nextIndex)
                {
                    nextIndex = nextApp;
                    nextType = "app";
                }

                if (nextClose >= 0 && nextClose < nextIndex)
                {
                    nextIndex = nextClose;
                    nextType = closeArtifact;
                }

                if (nextIndex == int.MaxValue)
                {
                    break;
                }

                if (nextType == closeArtifact)
                {
                    if (stack.Count > 0)
                    {
                        stack.Pop();
                    }
                    index = nextIndex + closeArtifact.Length;
                    continue;
                }

                stack.Push(nextType);
                index = nextIndex + 1;
            }

            return stack.Count > 0 ? stack.Peek() : null;
        }

        private void PublishArtifactProductionState(string artifactType)
        {
            if (ActivityLogPresenter == null)
            {
                return;
            }

            if (artifactType == "document")
            {
                ActivityLogPresenter.AppendWritingLog("artifact を作成しています");
            }
            else if (artifactType == "code")
            {
                ActivityLogPresenter.AppendTypingLog("artifact を作成しています");
            }
            else if (artifactType == "app")
            {
                ActivityLogPresenter.AppendDrawingLog("artifact を作成しています");
            }
        }

        private bool IsArtifactProductionActive()
        {
            return !string.IsNullOrWhiteSpace(activeStreamArtifactType);
        }

        private string GetArtifactIntentTypeSafely()
        {
            var llmService = DialogProcessor?.LLMService;
            if (llmService == null)
            {
                return null;
            }

            var llmType = llmService.GetType();
            if (llmType.Name != "ArtifactAwareChatGPTService")
            {
                return null;
            }

            var lastIntentDecisionProperty = llmType.GetProperty("LastIntentDecision", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (lastIntentDecisionProperty == null)
            {
                return null;
            }

            var decision = lastIntentDecisionProperty.GetValue(llmService);
            if (decision == null)
            {
                return null;
            }

            var normalizedArtifactTypeProperty = decision.GetType().GetProperty("NormalizedArtifactType", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (normalizedArtifactTypeProperty == null)
            {
                return null;
            }

            return normalizedArtifactTypeProperty.GetValue(decision) as string;
        }

        private void ForceArtifactProductionAnimationState(string artifactType)
        {
            if (artifactType == "document")
            {
                SetWorkAnimationState(WorkAnimationState.Writing, forceReplay: true);
            }
            else if (artifactType == "code")
            {
                SetWorkAnimationState(WorkAnimationState.Typing, forceReplay: true);
            }
            else if (artifactType == "app")
            {
                SetWorkAnimationState(WorkAnimationState.Drawing, forceReplay: true);
            }
        }

        private void EnsureArtifactProductionAnimationPriority()
        {
            if (!prioritizeArtifactProductionOverPageReading || !IsArtifactProductionActive())
            {
                return;
            }

            ForceArtifactProductionAnimationState(activeStreamArtifactType);
        }

        private bool ShouldKeepWorkAnimationAfterDialogLifecycle()
        {
            if (!keepWorkAnimationOnDialogEnd)
            {
                return false;
            }

            if (IsArtifactProductionActive())
            {
                return true;
            }

            return activeWorkAnimationState != WorkAnimationState.None && !string.IsNullOrWhiteSpace(currentWorkAnimationName);
        }

        private void TrySwitchToArtifactProductionState()
        {
            UpdateArtifactProductionStateFromStream();
            EnsureArtifactProductionAnimationPriority();
        }

        private void SetWorkAnimationState(WorkAnimationState state, bool forceReplay = false)
        {
            if (!enableWorkAnimations || ModelController == null)
            {
                return;
            }

            if (!forceReplay && activeWorkAnimationState == state)
            {
                return;
            }

            activeWorkAnimationState = state;
            EnsureCurrentWorkAnimationStillPlaying(forceReplay);
        }

        private void EnsureActiveWorkAnimationStillPlaying()
        {
            if (!enableWorkAnimations || ModelController == null || activeWorkAnimationState == WorkAnimationState.None)
            {
                return;
            }

            EnsureCurrentWorkAnimationStillPlaying(false);
        }

        private void EnsureCurrentWorkAnimationStillPlaying(bool forceReplay)
        {
            var animationName = GetAnimationNameForState(activeWorkAnimationState);
            if (string.IsNullOrWhiteSpace(animationName))
            {
                return;
            }

            if (!forceReplay && currentWorkAnimationName == animationName)
            {
                return;
            }

            PlayWorkAnimation(animationName, forceReplay);
        }

        private string GetAnimationNameForState(WorkAnimationState state)
        {
            switch (state)
            {
                case WorkAnimationState.Searching: return searchingAnimationName;
                case WorkAnimationState.Reading: return readingAnimationName;
                case WorkAnimationState.Writing: return writingAnimationName;
                case WorkAnimationState.Typing: return typingAnimationName;
                case WorkAnimationState.Drawing: return drawingAnimationName;
                case WorkAnimationState.Error: return errorAnimationName;
                default: return null;
            }
        }

        private void PlayWorkAnimation(string animationName, bool allowSameAnimationRefresh = false)
        {
            if (!enableWorkAnimations || string.IsNullOrWhiteSpace(animationName) || ModelController == null)
            {
                return;
            }

            if (!ModelController.IsAnimationRegistered(animationName))
            {
                return;
            }

            if (!allowSameAnimationRefresh && currentWorkAnimationName == animationName)
            {
                return;
            }

            ModelController.StopIdling();
            ModelController.Animate(new List<Model.Animation>()
            {
                ModelController.GetRegisteredAnimation(animationName)
            });
            currentWorkAnimationName = animationName;
        }

        private void TryPlayErrorWorkAnimation()
        {
            if (string.IsNullOrWhiteSpace(errorAnimationName))
            {
                return;
            }

            activeWorkAnimationState = WorkAnimationState.Error;
            PlayWorkAnimation(errorAnimationName, true);
        }

        private void ClearWorkAnimationState(bool startIdling = false)
        {
            activeWorkAnimationState = WorkAnimationState.None;
            currentWorkAnimationName = null;

            if (startIdling && ModelController != null)
            {
                ModelController.StartIdling(true);
            }
        }

        private void ResetCurrentWorkAnimation()
        {
            activeWorkAnimationState = WorkAnimationState.None;
            currentWorkAnimationName = null;
        }

        public async UniTask StopChatAsync(bool continueDialog = false)
        {
            if (continueDialog)
            {
                await DialogProcessor.StopDialog();
            }
            else
            {
                await DialogProcessor.StopDialog(waitForIdling: true);
                Mode = AvatarMode.Idle;
                modeTimer = idleTimeout;
            }
        }

        public void AddProcessingPresentaion(List<Model.Animation> animations, List<FaceExpression> faces)
        {
            ProcessingPresentations.Add(new ProcessingPresentation()
            {
                Animations = animations,
                Faces = faces
            });
        }

        private async UniTask OnErrorAsyncDefault(string text, Dictionary<string, object> payloads, Exception ex, CancellationToken token)
        {
            var errorAnimatedVoiceRequest = new AnimatedVoiceRequest();

            if (!string.IsNullOrEmpty(ErrorVoice))
            {
                errorAnimatedVoiceRequest.AddVoice(ErrorVoice);
            }
            if (!string.IsNullOrEmpty(ErrorFace))
            {
                errorAnimatedVoiceRequest.AddFace(ErrorFace, 5.0f);
            }
            if (!string.IsNullOrEmpty(ErrorAnimationParamKey))
            {
                errorAnimatedVoiceRequest.AddAnimation(ErrorAnimationParamKey, ErrorAnimationParamValue, 5.0f);
            }

            await ModelController.AnimatedSay(errorAnimatedVoiceRequest, token);
        }

        private async UniTask OnSpeechListenerRecognized(string text)
        {
            if (string.IsNullOrEmpty(text) || Mode == AvatarMode.Disabled) return;

            if (!string.IsNullOrEmpty(ExtractCancelWord(text)))
            {
                await StopChatAsync();
            }
            else if (!string.IsNullOrEmpty(ExtractInterruptWord(text)))
            {
                await StopChatAsync(continueDialog: true);
            }
            else if (Mode >= AvatarMode.Conversation)
            {
                _ = DialogProcessor.StartDialogAsync(text, payloads: GetPayloads?.Invoke());
            }
            else if (!string.IsNullOrEmpty(ExtractWakeWord(text)))
            {
                if (OnWakeAsync != null)
                {
                    await OnWakeAsync(text);
                }

                var payloads = GetPayloads?.Invoke();
                if (payloads == null || payloads.Count == 0)
                {
                    payloads = new Dictionary<string, object>();
                }
                payloads["IsWakeword"] = true;
                _ = DialogProcessor.StartDialogAsync(text, payloads: payloads);
            }
        }

        private void OnBargeIn()
        {
            if (!StopResponseOnBargeIn) return;

            if (Mode >= AvatarMode.Conversation && DialogProcessor.Status == DialogProcessor.DialogStatus.Responding)
            {
                _ = StopChatAsync(continueDialog: true);
            }
        }

        public void ChangeSpeechListener(ISpeechListener speechListener)
        {
            SpeechListener.StopListening();
            SpeechListener = speechListener;
            SpeechListener.OnRecognized = OnSpeechListenerRecognized;
            SpeechListener.OnBargeIn = OnBargeIn;
        }

        public class ProcessingPresentation
        {
            public List<Model.Animation> Animations { get; set; } = new List<Model.Animation>();
            public List<FaceExpression> Faces { get; set; }
        }

        [Serializable]
        public class WordWithAllowance
        {
            public string Text;
            public int PrefixAllowance = 4;
            public int SuffixAllowance = 4;
        }
    }
}
*/




using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using UnityEngine;
using UnityEngine.Audio;
using Cysharp.Threading.Tasks;
using ChatdollKit.Dialog;
using ChatdollKit.LLM;
using ChatdollKit.Model;
using ChatdollKit.SpeechListener;
using ChatdollKit.SpeechSynthesizer;

namespace ChatdollKit
{
    public class AIAvatar : MonoBehaviour
    {
        public static string VERSION = "0.8.16";

        [Header("Avatar lifecycle settings")]
        [SerializeField] private float conversationTimeout = 10.0f;
        [SerializeField] private float idleTimeout = 60.0f;
        private float modeTimer = 60.0f;

        public enum AvatarMode
        {
            Disabled,
            Sleep,
            Idle,
            Conversation,
        }

        public AvatarMode Mode { get; private set; } = AvatarMode.Idle;
        private AvatarMode previousMode = AvatarMode.Idle;

        [Header("SpeechListener settings")]
        public float VoiceRecognitionThresholdDB = -50.0f;
        public float VoiceRecognitionRaisedThresholdDB = -15.0f;

        [SerializeField] private float conversationSilenceDurationThreshold = 0.4f;
        [SerializeField] private float conversationMinRecordingDuration = 0.3f;
        [SerializeField] private float conversationMaxRecordingDuration = 10.0f;
        [SerializeField] private float idleSilenceDurationThreshold = 0.3f;
        [SerializeField] private float idleMinRecordingDuration = 0.2f;
        [SerializeField] private float idleMaxRecordingDuration = 3.0f;
        [SerializeField] private bool showMessageWindowOnWake = true;

        public enum MicrophoneMuteStrategy
        {
            None,
            Threshold,
            Mute,
            StopDevice,
            StopListener
        }

        public MicrophoneMuteStrategy MicrophoneMuteBy = MicrophoneMuteStrategy.Mute;

        [Header("Conversation settings")]
        public bool StopResponseOnBargeIn = true;
        public List<WordWithAllowance> WakeWords;
        public List<string> CancelWords;
        public List<WordWithAllowance> InterruptWords;
        public List<string> IgnoreWords = new List<string>() { "。", "、", "？", "！" };
        public int WakeLength;
        public string BackgroundRequestPrefix = "$";

        private AudioMixer characterAudioMixer;
        [SerializeField] private string characterVolumeParameter = "CharacterVolume";
        [SerializeField] private float maxCharacterVolumeDb = 0.0f;

        public float MaxCharacterVolumeDb
        {
            get => maxCharacterVolumeDb;
            set => SetCharacterMaxVolumeDb(value);
        }

        private bool isCharacterMuted;
        public bool IsCharacterMuted
        {
            get => isCharacterMuted;
            set => MuteCharacter(value);
        }

        [Header("Display timing settings")]
        [SerializeField] private int responseDisplayHoldMs = 1000;

        [Header("Work animation settings")]
        [SerializeField] private bool enableWorkAnimations = true;
        [SerializeField] private string searchingAnimationName = "search";
        [SerializeField] private string readingAnimationName = "reading";
        [SerializeField] private string writingAnimationName = "writing";
        [SerializeField] private string typingAnimationName = "typing";
        [SerializeField] private string drawingAnimationName = "drawing";
        [SerializeField] private string errorAnimationName = "error";
        [SerializeField] private bool allowTemporaryReadingDuringArtifactProduction = true;
        [SerializeField] private bool prioritizeArtifactProductionOverPageReading = true;
        [SerializeField] private bool keepWorkAnimationOnDialogEnd = true;
        [SerializeField] private float researchSessionGraceSeconds = 8.0f;
        [SerializeField] private float workAnimationRefreshIntervalSeconds = 0.75f;
        [SerializeField] private bool preferSearchingAnimationDuringResearch = true;

        [Header("ChatdollKit components")]
        public ModelController ModelController;
        public DialogProcessor DialogProcessor;
        public LLMContentProcessor LLMContentProcessor;
        public IMicrophoneManager MicrophoneManager;
        public ISpeechListener SpeechListener;
        public MessageWindowBase UserMessageWindow;
        public MessageWindowBase CharacterMessageWindow;
        public AgentActivityLogPresenter ActivityLogPresenter;

        [Header("Error")]
        [SerializeField] private string ErrorVoice;
        [SerializeField] private string ErrorFace;
        [SerializeField] private string ErrorAnimationParamKey;
        [SerializeField] private int ErrorAnimationParamValue;

        private DialogProcessor.DialogStatus previousDialogStatus = DialogProcessor.DialogStatus.Idling;
        public Func<Dictionary<string, object>> GetPayloads { get; set; }
        public Func<string, UniTask> OnWakeAsync { get; set; }
        public List<ProcessingPresentation> ProcessingPresentations = new List<ProcessingPresentation>();

        private Action<string> activityLogSearchHandler;
        private Action<string> activityLogUrlHandler;
        private Action<string> activityLogSummaryHandler;
        private Action<string> activityLogWritingHandler;
        private Action<string> activityLogTypingHandler;
        private Action<string> activityLogDrawingHandler;
        private Action<string> activityLogResearchCompletedHandler;

        private enum WorkAnimationState
        {
            None,
            Searching,
            Reading,
            Writing,
            Typing,
            Drawing,
            Error,
        }

        private WorkAnimationState activeWorkAnimationState = WorkAnimationState.None;
        private string currentWorkAnimationName;
        private string currentArtifactType;
        private object currentStreamingSession;
        private string activeStreamArtifactType;
        private bool isResearchSessionActive;
        private float lastResearchActivityTime = -999f;
        private float lastWorkAnimationRefreshTime = -999f;

        private void Awake()
        {
            MicrophoneManager = MicrophoneManager ?? gameObject.GetComponent<IMicrophoneManager>();
            ModelController = ModelController ?? gameObject.GetComponent<ModelController>();
            DialogProcessor = DialogProcessor ?? gameObject.GetComponent<DialogProcessor>();
            LLMContentProcessor = LLMContentProcessor ?? gameObject.GetComponent<LLMContentProcessor>();
            ActivityLogPresenter = ActivityLogPresenter ?? gameObject.GetComponent<AgentActivityLogPresenter>();

            TrySubscribeActivityLogPresenter();

            if (LLMContentProcessor != null)
            {
                LLMContentProcessor.HandleActivityLog = (type, content) =>
                {
                    HandleActivityLog(type, content);
                };
            }

            MicrophoneManager.SetNoiseGateThresholdDb(VoiceRecognitionThresholdDB);

            ModelController.SpeechController.OnSayStart = async (voice, token) =>
            {
                if (!string.IsNullOrWhiteSpace(voice.Text))
                {
                    ActivityLogPresenter?.AppendLog($"発話: {voice.Text}");
                }

                UpdateArtifactProductionStateFromStream();
                if (!IsArtifactProductionActive())
                {
                    ActivityLogPresenter?.SetStatus("話しています");
                }

                if (!string.IsNullOrEmpty(voice.Text) && CharacterMessageWindow != null)
                {
                    if (voice.PreGap > 0)
                    {
                        await UniTask.Delay((int)(voice.PreGap * 1000), cancellationToken: token);
                    }
                    _ = CharacterMessageWindow.ShowMessageAsync(voice.Text, token);
                }
            };

            ModelController.SpeechController.OnSayEnd = () =>
            {
                UpdateArtifactProductionStateFromStream();
                if (!IsArtifactProductionActive())
                {
                    ActivityLogPresenter?.SetStatus("応答待機中");
                }
            };

            var neutralFaceRequest = new List<FaceExpression>() { new FaceExpression("Neutral") };
            DialogProcessor.OnRequestRecievedAsync = async (text, payloads, token) =>
            {
                ActivityLogPresenter?.SetStatus("入力を受け取りました");
                ActivityLogPresenter?.AppendLog($"ユーザー入力: {text}");

                currentArtifactType = null;
                currentStreamingSession = null;
                activeStreamArtifactType = null;
                EndResearchSession(resetToIdleState: false);
                ResetCurrentWorkAnimation();
                CharacterMessageWindow?.Hide();

                if (MicrophoneMuteBy == MicrophoneMuteStrategy.StopDevice)
                {
                    MicrophoneManager.StopMicrophone();
                }
                else if (MicrophoneMuteBy == MicrophoneMuteStrategy.StopListener)
                {
                    SpeechListener.StopListening();
                }
                else if (MicrophoneMuteBy == MicrophoneMuteStrategy.Mute)
                {
                    MicrophoneManager.MuteMicrophone(true);
                }
                else if (MicrophoneMuteBy == MicrophoneMuteStrategy.Threshold)
                {
                    MicrophoneManager.SetNoiseGateThresholdDb(VoiceRecognitionRaisedThresholdDB);
                }

                if (ProcessingPresentations.Count > 0)
                {
                    var animAndFace = ProcessingPresentations[UnityEngine.Random.Range(0, ProcessingPresentations.Count)];
                    ModelController.StopIdling();
                    ModelController.Animate(animAndFace.Animations);
                    ModelController.FaceController.SetFace(animAndFace.Faces);
                }

                if (UserMessageWindow != null && !string.IsNullOrEmpty(text))
                {
                    if (!showMessageWindowOnWake && payloads != null && payloads.ContainsKey("IsWakeword") && (bool)payloads["IsWakeword"])
                    {
                    }
                    else if (text.StartsWith(BackgroundRequestPrefix))
                    {
                    }
                    else
                    {
                        await UserMessageWindow.ShowMessageAsync(text, token);
                    }
                }

                ModelController.FaceController.SetFace(neutralFaceRequest);
            };

            DialogProcessor.OnBeforeProcessContentStreamAsync = async (llmSession, token) =>
            {
                ActivityLogPresenter?.SetStatus("応答を解析しています");
                ActivityLogPresenter?.AppendLog("ストリーム解析を開始しました");
                currentStreamingSession = llmSession;
                activeStreamArtifactType = null;
                TriggerWorkAnimationForArtifactIntent();
                await UniTask.CompletedTask;
            };

            DialogProcessor.OnResponseShownAsync = async (text, payloads, llmSession, token) =>
            {
                currentStreamingSession = llmSession;
                UpdateArtifactProductionStateFromStream();
                ActivityLogPresenter?.AppendLog("応答の表示を完了しました");
                if (!IsArtifactProductionActive())
                {
                    ActivityLogPresenter?.SetStatus("応答表示が完了しました");
                }
                await UniTask.CompletedTask;
            };

#pragma warning disable CS1998
            DialogProcessor.OnEndAsync = async (endConversation, token) =>
            {
                currentStreamingSession = null;
                activeStreamArtifactType = null;
                if (!IsResearchSessionActive())
                {
                    ActivityLogPresenter?.SetStatus("待機中");
                }
                ActivityLogPresenter?.AppendLog("対話処理が終了しました");

                if (responseDisplayHoldMs > 0)
                {
                    await UniTask.Delay(responseDisplayHoldMs, cancellationToken: token);
                }

                CharacterMessageWindow?.Hide();

                if (MicrophoneMuteBy == MicrophoneMuteStrategy.StopDevice)
                {
                    MicrophoneManager.StartMicrophone();
                }
                else if (MicrophoneMuteBy == MicrophoneMuteStrategy.StopListener)
                {
                    SpeechListener.StartListening();
                }
                else if (MicrophoneMuteBy == MicrophoneMuteStrategy.Mute)
                {
                    MicrophoneManager.MuteMicrophone(false);
                }
                else if (MicrophoneMuteBy == MicrophoneMuteStrategy.Threshold)
                {
                    MicrophoneManager.SetNoiseGateThresholdDb(VoiceRecognitionThresholdDB);
                }

                if (endConversation)
                {
                    Mode = AvatarMode.Idle;
                    modeTimer = idleTimeout;

                    if (!token.IsCancellationRequested)
                    {
                        if (ShouldKeepWorkAnimationAfterDialogLifecycle())
                        {
                            EnsureArtifactProductionAnimationPriority();
                            EnsureResearchAnimationPriority();
                            EnsureActiveWorkAnimationStillPlaying();
                        }
                        else
                        {
                            currentArtifactType = null;
                            EndResearchSession(resetToIdleState: false);
                            ClearWorkAnimationState(startIdling: true);
                        }
                    }
                }
            };

            DialogProcessor.OnStopAsync = async (forSuccessiveDialog) =>
            {
                ModelController.SpeechController.StopSpeech();
                CharacterMessageWindow?.Hide();

                if (!forSuccessiveDialog)
                {
                    if (ShouldKeepWorkAnimationAfterDialogLifecycle())
                    {
                        EnsureArtifactProductionAnimationPriority();
                        EnsureActiveWorkAnimationStillPlaying();
                    }
                    else
                    {
                        currentArtifactType = null;
                        ClearWorkAnimationState(startIdling: true);
                    }
                }
            };
#pragma warning restore CS1998

            DialogProcessor.OnErrorAsync = async (text, payloads, ex, token) =>
            {
                currentStreamingSession = null;
                activeStreamArtifactType = null;
                EndResearchSession(resetToIdleState: false);
                ActivityLogPresenter?.SetStatus("エラー");
                ActivityLogPresenter?.AppendLog($"エラー: {ex.Message}");
                TryPlayErrorWorkAnimation();
                await OnErrorAsyncDefault(text, payloads, ex, token);
            };

            LLMContentProcessor.HandleSplittedText = (contentItem) =>
            {
                var avreq = ModelController.ToAnimatedVoiceRequest(contentItem.Text, contentItem.Language);
                avreq.StartIdlingOnEnd = contentItem.IsFirstItem;
                if (contentItem.IsFirstItem && avreq.AnimatedVoices[0].Faces.Count == 0)
                {
                    avreq.AddFace("Neutral");
                }
                contentItem.Data = avreq;
            };

#pragma warning disable CS1998
            LLMContentProcessor.ProcessContentItemAsync = async (contentItem, token) =>
            {
                if (contentItem.Data is AnimatedVoiceRequest avreq)
                {
                    foreach (var av in avreq.AnimatedVoices)
                    {
                        foreach (var v in av.Voices)
                        {
                            if (v.Text.Trim() == string.Empty) continue;
                            ModelController.SpeechController.PrefetchVoices(new List<Voice>()
                            {
                                new Voice(v.Text, 0.0f, 0.0f, v.TTSConfig, true, string.Empty)
                            }, token);
                        }
                    }
                }
            };
#pragma warning restore CS1998

            LLMContentProcessor.ShowContentItemAsync = async (contentItem, cancellationToken) =>
            {
                if (contentItem.Data is AnimatedVoiceRequest avreq)
                {
                    await ModelController.AnimatedSay(avreq, cancellationToken);
                }
            };

            foreach (var speechListener in gameObject.GetComponents<ISpeechListener>())
            {
                if (speechListener.IsEnabled)
                {
                    Debug.Log($"SpeechListener: {speechListener.GetType().Name}");
                    SpeechListener = speechListener;
                    SpeechListener.OnRecognized = OnSpeechListenerRecognized;
                    SpeechListener.OnBargeIn = OnBargeIn;
                    SpeechListener.ChangeSessionConfig(
                        silenceDurationThreshold: idleSilenceDurationThreshold,
                        minRecordingDuration: idleMinRecordingDuration,
                        maxRecordingDuration: idleMaxRecordingDuration
                    );
                    break;
                }
            }
            if (SpeechListener == null)
            {
                Debug.LogWarning("Enabled SpeechListener not found.");
            }

            foreach (var speechSynthesizer in gameObject.GetComponents<ISpeechSynthesizer>())
            {
                if (speechSynthesizer.IsEnabled)
                {
                    Debug.Log($"SpeechSynthesizer: {speechSynthesizer.GetType().Name}");
                    ModelController.SpeechController.SpeechSynthesizerFunc = speechSynthesizer.GetAudioClipAsync;
                    break;
                }
            }
            if (ModelController.SpeechController.SpeechSynthesizerFunc == null)
            {
                Debug.LogWarning("Enabled SpeechSynthesizer not found.");
            }

            if (ModelController.SpeechController.AudioSource.outputAudioMixerGroup != null)
            {
                characterAudioMixer = ModelController.SpeechController.AudioSource.outputAudioMixerGroup.audioMixer;
            }
        }

        private void Start()
        {
            if (characterAudioMixer != null)
            {
                characterAudioMixer.SetFloat(characterVolumeParameter, maxCharacterVolumeDb);
            }
        }

        private void Update()
        {
            UpdateMode();
            UpdateArtifactProductionStateFromStream();
            UpdateResearchSession();
            EnsureArtifactProductionAnimationPriority();
            EnsureResearchAnimationPriority();
            EnsureActiveWorkAnimationStillPlaying();

            if (DialogProcessor.Status == DialogProcessor.DialogStatus.Idling)
            {
                if (Mode == AvatarMode.Conversation)
                {
                    if (DialogProcessor.Status != previousDialogStatus)
                    {
                        UserMessageWindow?.Show("Listening...");
                    }
                }
                else
                {
                    if (Mode != previousMode)
                    {
                        UserMessageWindow?.Hide();
                    }
                }
            }

            if (Mode != previousMode)
            {
                if (Mode == AvatarMode.Conversation)
                {
                    SpeechListener.ChangeSessionConfig(
                        silenceDurationThreshold: conversationSilenceDurationThreshold,
                        minRecordingDuration: conversationMinRecordingDuration,
                        maxRecordingDuration: conversationMaxRecordingDuration
                    );
                }
                else
                {
                    SpeechListener.ChangeSessionConfig(
                        silenceDurationThreshold: idleSilenceDurationThreshold,
                        minRecordingDuration: idleMinRecordingDuration,
                        maxRecordingDuration: idleMaxRecordingDuration
                    );
                }
            }

            previousDialogStatus = DialogProcessor.Status;
            previousMode = Mode;
        }

        private void HandleActivityLog(string type, string content)
        {
            if (ActivityLogPresenter == null)
            {
                return;
            }

            var normalizedType = string.IsNullOrWhiteSpace(type) ? string.Empty : type.Trim().ToLowerInvariant();
            var trimmedContent = content?.Trim() ?? string.Empty;

            switch (normalizedType)
            {
                case "search_query":
                case "search_started":
                    if (!IsArtifactProductionActive() || !prioritizeArtifactProductionOverPageReading)
                    {
                        ActivityLogPresenter.AppendSearchStartedLog(trimmedContent);
                    }
                    break;

                case "search_results":
                case "search_result_count":
                case "search_results_count":
                    if (!IsArtifactProductionActive() || !prioritizeArtifactProductionOverPageReading)
                    {
                        ActivityLogPresenter.AppendSearchResultsLog(trimmedContent);
                    }
                    break;

                case "open_url":
                case "url_opened":
                    if (!IsArtifactProductionActive() || allowTemporaryReadingDuringArtifactProduction || !prioritizeArtifactProductionOverPageReading)
                    {
                        ActivityLogPresenter.AppendUrlLog(trimmedContent);
                    }
                    break;

                case "page_reading":
                case "url_reading":
                case "page_confirming":
                    if (!IsArtifactProductionActive() || allowTemporaryReadingDuringArtifactProduction || !prioritizeArtifactProductionOverPageReading)
                    {
                        ActivityLogPresenter.AppendPageReadingLog(trimmedContent);
                    }
                    break;

                case "summary":
                case "research_summary":
                    if (!IsArtifactProductionActive())
                    {
                        ActivityLogPresenter.AppendResearchSummaryLog(trimmedContent);
                    }
                    break;

                case "research_complete":
                case "research_completed":
                    ActivityLogPresenter.AppendResearchCompletedLog(trimmedContent);
                    break;

                case "writing":
                case "document_writing":
                    ActivityLogPresenter.AppendWritingLog(trimmedContent);
                    break;

                case "typing":
                case "code_writing":
                    ActivityLogPresenter.AppendTypingLog(trimmedContent);
                    break;

                case "drawing":
                case "app_building":
                    ActivityLogPresenter.AppendDrawingLog(trimmedContent);
                    break;

                case "plan":
                    ActivityLogPresenter.AppendLog($"計画: {trimmedContent}");
                    if (!IsArtifactProductionActive())
                    {
                        ActivityLogPresenter.SetStatus("作業中");
                    }
                    break;

                default:
                    ActivityLogPresenter.AppendLog($"作業: {trimmedContent}");
                    if (!IsArtifactProductionActive())
                    {
                        ActivityLogPresenter.SetStatus("作業中");
                    }
                    break;
            }
        }

        private void UpdateMode()
        {
            if (DialogProcessor.Status != DialogProcessor.DialogStatus.Idling &&
                DialogProcessor.Status != DialogProcessor.DialogStatus.Error)
            {
                Mode = AvatarMode.Conversation;
                modeTimer = conversationTimeout;
                return;
            }

            if (Mode == AvatarMode.Sleep)
            {
                return;
            }

            modeTimer -= Time.deltaTime;
            if (modeTimer > 0)
            {
                return;
            }

            if (Mode == AvatarMode.Conversation)
            {
                Mode = AvatarMode.Idle;
                modeTimer = idleTimeout;
            }
            else if (Mode == AvatarMode.Idle)
            {
                Mode = AvatarMode.Sleep;
                modeTimer = 0.0f;
            }
        }

        private void MuteCharacter(bool mute)
        {
            if (characterAudioMixer == null) return;
            characterAudioMixer.SetFloat(characterVolumeParameter, mute ? -80.0f : maxCharacterVolumeDb);
            isCharacterMuted = mute;
        }

        private void SetCharacterMaxVolumeDb(float volumeDb)
        {
            if (characterAudioMixer == null) return;
            maxCharacterVolumeDb = Mathf.Clamp(volumeDb, -80.0f, 0.0f);
            if (!isCharacterMuted)
            {
                characterAudioMixer.SetFloat(characterVolumeParameter, maxCharacterVolumeDb);
            }
        }

        private string ExtractWakeWord(string text)
        {
            var textLower = text.ToLower();
            foreach (var iw in IgnoreWords)
            {
                textLower = textLower.Replace(iw.ToLower(), string.Empty);
            }

            foreach (var ww in WakeWords)
            {
                var wwText = ww.Text.ToLower();
                if (textLower.Contains(wwText))
                {
                    var prefix = textLower.Substring(0, textLower.IndexOf(wwText));
                    var suffix = textLower.Substring(textLower.IndexOf(wwText) + wwText.Length);

                    if (prefix.Length <= ww.PrefixAllowance && suffix.Length <= ww.SuffixAllowance)
                    {
                        return text;
                    }
                }
            }

            if (WakeLength > 0 && textLower.Length >= WakeLength)
            {
                return text;
            }

            return string.Empty;
        }

        private string ExtractCancelWord(string text)
        {
            var textLower = text.ToLower().Trim();
            foreach (var iw in IgnoreWords)
            {
                textLower = textLower.Replace(iw.ToLower(), string.Empty);
            }

            foreach (var cw in CancelWords)
            {
                if (textLower == cw.ToLower())
                {
                    return cw;
                }
            }

            return string.Empty;
        }

        private string ExtractInterruptWord(string text)
        {
            var textLower = text.ToLower();
            foreach (var iw in IgnoreWords)
            {
                textLower = textLower.Replace(iw.ToLower(), string.Empty);
            }

            foreach (var w in InterruptWords)
            {
                var itrwText = w.Text.ToLower();
                if (textLower.Contains(itrwText))
                {
                    var prefix = textLower.Substring(0, textLower.IndexOf(itrwText));
                    var suffix = textLower.Substring(textLower.IndexOf(itrwText) + itrwText.Length);

                    if (prefix.Length <= w.PrefixAllowance && suffix.Length <= w.SuffixAllowance)
                    {
                        return text;
                    }
                }
            }

            return string.Empty;
        }

        public void Chat(string text = null, Dictionary<string, object> payloads = null)
        {
            if (string.IsNullOrEmpty(text?.Trim()))
            {
                if (WakeWords.Count > 0)
                {
                    text = WakeWords[0].Text;
                }
                else
                {
                    Debug.LogWarning("Can't start chat without request text");
                    return;
                }
            }

            _ = DialogProcessor.StartDialogAsync(text, payloads);
        }

        public void StopChat(bool continueDialog = false)
        {
            _ = StopChatAsync(continueDialog);
        }

        private void OnDestroy()
        {
            TryUnsubscribeActivityLogPresenter();
        }

        private void TrySubscribeActivityLogPresenter()
        {
            if (ActivityLogPresenter == null)
            {
                return;
            }

            activityLogSearchHandler = content =>
            {
                MarkResearchActivity();
                if (!IsArtifactProductionActive() || !prioritizeArtifactProductionOverPageReading)
                {
                    SetWorkAnimationState(WorkAnimationState.Searching, forceReplay: true);
                }
            };

            activityLogUrlHandler = content =>
            {
                MarkResearchActivity();
                if (!IsArtifactProductionActive())
                {
                    SetWorkAnimationState(WorkAnimationState.Reading, forceReplay: true);
                }
                else if (allowTemporaryReadingDuringArtifactProduction)
                {
                    SetWorkAnimationState(WorkAnimationState.Reading, forceReplay: true);
                }
            };

            activityLogSummaryHandler = content =>
            {
                MarkResearchActivity();
                if (!IsArtifactProductionActive())
                {
                    SetWorkAnimationState(WorkAnimationState.Reading, forceReplay: true);
                }
            };

            activityLogWritingHandler = _ =>
            {
                EndResearchSession(resetToIdleState: false);
                SetWorkAnimationState(WorkAnimationState.Writing, forceReplay: true);
            };

            activityLogTypingHandler = _ =>
            {
                EndResearchSession(resetToIdleState: false);
                SetWorkAnimationState(WorkAnimationState.Typing, forceReplay: true);
            };

            activityLogDrawingHandler = _ =>
            {
                EndResearchSession(resetToIdleState: false);
                SetWorkAnimationState(WorkAnimationState.Drawing, forceReplay: true);
            };

            activityLogResearchCompletedHandler = _ =>
            {
                EndResearchSession(resetToIdleState: !IsArtifactProductionActive());
            };

            AddActionStringHandler(ActivityLogPresenter, "OnSearchLogged", activityLogSearchHandler);
            AddActionStringHandler(ActivityLogPresenter, "OnUrlLogged", activityLogUrlHandler);
            AddActionStringHandler(ActivityLogPresenter, "OnSummaryLogged", activityLogSummaryHandler);
            AddActionStringHandler(ActivityLogPresenter, "OnWritingLogged", activityLogWritingHandler);
            AddActionStringHandler(ActivityLogPresenter, "OnTypingLogged", activityLogTypingHandler);
            AddActionStringHandler(ActivityLogPresenter, "OnDrawingLogged", activityLogDrawingHandler);
            AddActionStringHandler(ActivityLogPresenter, "OnResearchCompleted", activityLogResearchCompletedHandler);
        }

        private void TryUnsubscribeActivityLogPresenter()
        {
            if (ActivityLogPresenter == null)
            {
                return;
            }

            if (activityLogSearchHandler != null) RemoveActionStringHandler(ActivityLogPresenter, "OnSearchLogged", activityLogSearchHandler);
            if (activityLogUrlHandler != null) RemoveActionStringHandler(ActivityLogPresenter, "OnUrlLogged", activityLogUrlHandler);
            if (activityLogSummaryHandler != null) RemoveActionStringHandler(ActivityLogPresenter, "OnSummaryLogged", activityLogSummaryHandler);
            if (activityLogWritingHandler != null) RemoveActionStringHandler(ActivityLogPresenter, "OnWritingLogged", activityLogWritingHandler);
            if (activityLogTypingHandler != null) RemoveActionStringHandler(ActivityLogPresenter, "OnTypingLogged", activityLogTypingHandler);
            if (activityLogDrawingHandler != null) RemoveActionStringHandler(ActivityLogPresenter, "OnDrawingLogged", activityLogDrawingHandler);
            if (activityLogResearchCompletedHandler != null) RemoveActionStringHandler(ActivityLogPresenter, "OnResearchCompleted", activityLogResearchCompletedHandler);
        }

        private void AddActionStringHandler(object target, string memberName, Action<string> handler)
        {
            var targetType = target.GetType();
            var eventInfo = targetType.GetEvent(memberName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (eventInfo != null)
            {
                eventInfo.AddEventHandler(target, handler);
                return;
            }

            var fieldInfo = targetType.GetField(memberName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (fieldInfo != null && typeof(Action<string>).IsAssignableFrom(fieldInfo.FieldType))
            {
                var existing = fieldInfo.GetValue(target) as Action<string>;
                fieldInfo.SetValue(target, existing + handler);
            }
        }

        private void RemoveActionStringHandler(object target, string memberName, Action<string> handler)
        {
            var targetType = target.GetType();
            var eventInfo = targetType.GetEvent(memberName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (eventInfo != null)
            {
                eventInfo.RemoveEventHandler(target, handler);
                return;
            }

            var fieldInfo = targetType.GetField(memberName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (fieldInfo != null && typeof(Action<string>).IsAssignableFrom(fieldInfo.FieldType))
            {
                var existing = fieldInfo.GetValue(target) as Action<string>;
                fieldInfo.SetValue(target, existing - handler);
            }
        }

        private void TriggerWorkAnimationForArtifactIntent()
        {
            currentArtifactType = GetArtifactIntentTypeSafely();
        }

        private void UpdateArtifactProductionStateFromStream()
        {
            if (currentStreamingSession == null)
            {
                return;
            }

            var buffer = GetStreamingBufferText(currentStreamingSession);
            if (string.IsNullOrWhiteSpace(buffer))
            {
                return;
            }

            var detectedArtifactType = DetectOpenArtifactTypeFromBuffer(buffer);
            if (detectedArtifactType == activeStreamArtifactType)
            {
                return;
            }

            activeStreamArtifactType = detectedArtifactType;

            if (string.IsNullOrEmpty(activeStreamArtifactType))
            {
                return;
            }

            PublishArtifactProductionState(activeStreamArtifactType);
            if (prioritizeArtifactProductionOverPageReading)
            {
                ForceArtifactProductionAnimationState(activeStreamArtifactType);
            }
        }

        private string GetStreamingBufferText(object session)
        {
            if (session == null)
            {
                return null;
            }

            var sessionType = session.GetType();

            var currentStreamBufferProperty = sessionType.GetProperty("CurrentStreamBuffer", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (currentStreamBufferProperty != null)
            {
                var currentStreamBuffer = currentStreamBufferProperty.GetValue(session) as string;
                if (!string.IsNullOrWhiteSpace(currentStreamBuffer))
                {
                    return currentStreamBuffer;
                }
            }

            var streamBufferProperty = sessionType.GetProperty("StreamBuffer", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (streamBufferProperty != null)
            {
                return streamBufferProperty.GetValue(session) as string;
            }

            return null;
        }

        private string DetectOpenArtifactTypeFromBuffer(string buffer)
        {
            if (string.IsNullOrWhiteSpace(buffer))
            {
                return null;
            }

            const string openDocument = "[ARTIFACT:type=document";
            const string openCode = "[ARTIFACT:type=code";
            const string openApp = "[ARTIFACT:type=app";
            const string closeArtifact = "[/ARTIFACT]";

            var stack = new Stack<string>();
            var index = 0;
            while (index < buffer.Length)
            {
                var nextDocument = buffer.IndexOf(openDocument, index, StringComparison.OrdinalIgnoreCase);
                var nextCode = buffer.IndexOf(openCode, index, StringComparison.OrdinalIgnoreCase);
                var nextApp = buffer.IndexOf(openApp, index, StringComparison.OrdinalIgnoreCase);
                var nextClose = buffer.IndexOf(closeArtifact, index, StringComparison.OrdinalIgnoreCase);

                var nextIndex = int.MaxValue;
                var nextType = (string)null;

                if (nextDocument >= 0 && nextDocument < nextIndex)
                {
                    nextIndex = nextDocument;
                    nextType = "document";
                }

                if (nextCode >= 0 && nextCode < nextIndex)
                {
                    nextIndex = nextCode;
                    nextType = "code";
                }

                if (nextApp >= 0 && nextApp < nextIndex)
                {
                    nextIndex = nextApp;
                    nextType = "app";
                }

                if (nextClose >= 0 && nextClose < nextIndex)
                {
                    nextIndex = nextClose;
                    nextType = closeArtifact;
                }

                if (nextIndex == int.MaxValue)
                {
                    break;
                }

                if (nextType == closeArtifact)
                {
                    if (stack.Count > 0)
                    {
                        stack.Pop();
                    }
                    index = nextIndex + closeArtifact.Length;
                    continue;
                }

                stack.Push(nextType);
                index = nextIndex + 1;
            }

            return stack.Count > 0 ? stack.Peek() : null;
        }

        private void PublishArtifactProductionState(string artifactType)
        {
            if (ActivityLogPresenter == null)
            {
                return;
            }

            if (artifactType == "document")
            {
                ActivityLogPresenter.AppendWritingLog("artifact を作成しています");
            }
            else if (artifactType == "code")
            {
                ActivityLogPresenter.AppendTypingLog("artifact を作成しています");
            }
            else if (artifactType == "app")
            {
                ActivityLogPresenter.AppendDrawingLog("artifact を作成しています");
            }
        }

        private bool IsArtifactProductionActive()
        {
            return !string.IsNullOrWhiteSpace(activeStreamArtifactType);
        }

        private string GetArtifactIntentTypeSafely()
        {
            var llmService = DialogProcessor?.LLMService;
            if (llmService == null)
            {
                return null;
            }

            var llmType = llmService.GetType();
            if (llmType.Name != "ArtifactAwareChatGPTService")
            {
                return null;
            }

            var lastIntentDecisionProperty = llmType.GetProperty("LastIntentDecision", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (lastIntentDecisionProperty == null)
            {
                return null;
            }

            var decision = lastIntentDecisionProperty.GetValue(llmService);
            if (decision == null)
            {
                return null;
            }

            var normalizedArtifactTypeProperty = decision.GetType().GetProperty("NormalizedArtifactType", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (normalizedArtifactTypeProperty == null)
            {
                return null;
            }

            return normalizedArtifactTypeProperty.GetValue(decision) as string;
        }

        private void ForceArtifactProductionAnimationState(string artifactType)
        {
            if (artifactType == "document")
            {
                SetWorkAnimationState(WorkAnimationState.Writing, forceReplay: true);
            }
            else if (artifactType == "code")
            {
                SetWorkAnimationState(WorkAnimationState.Typing, forceReplay: true);
            }
            else if (artifactType == "app")
            {
                SetWorkAnimationState(WorkAnimationState.Drawing, forceReplay: true);
            }
        }

        private void EnsureArtifactProductionAnimationPriority()
        {
            if (!prioritizeArtifactProductionOverPageReading || !IsArtifactProductionActive())
            {
                return;
            }

            ForceArtifactProductionAnimationState(activeStreamArtifactType);
        }

        private bool ShouldKeepWorkAnimationAfterDialogLifecycle()
        {
            if (!keepWorkAnimationOnDialogEnd)
            {
                return false;
            }

            if (IsArtifactProductionActive())
            {
                return true;
            }

            if (IsResearchSessionActive())
            {
                return true;
            }

            return activeWorkAnimationState != WorkAnimationState.None && !string.IsNullOrWhiteSpace(currentWorkAnimationName);
        }

        private void TrySwitchToArtifactProductionState()
        {
            UpdateArtifactProductionStateFromStream();
            EnsureArtifactProductionAnimationPriority();
        }

        private void SetWorkAnimationState(WorkAnimationState state, bool forceReplay = false)
        {
            if (!enableWorkAnimations || ModelController == null)
            {
                return;
            }

            var stateChanged = activeWorkAnimationState != state;
            activeWorkAnimationState = state;

            if (stateChanged || forceReplay)
            {
                EnsureCurrentWorkAnimationStillPlaying(true);
            }
        }

        private bool IsResearchSessionActive()
        {
            return isResearchSessionActive && Time.time - lastResearchActivityTime <= researchSessionGraceSeconds;
        }

        private void MarkResearchActivity()
        {
            isResearchSessionActive = true;
            lastResearchActivityTime = Time.time;
        }

        private void EndResearchSession(bool resetToIdleState)
        {
            isResearchSessionActive = false;
            lastResearchActivityTime = -999f;

            if (resetToIdleState && !IsArtifactProductionActive())
            {
                currentWorkAnimationName = null;
                ClearWorkAnimationState(startIdling: true);
            }
        }

        private void UpdateResearchSession()
        {
            if (!isResearchSessionActive)
            {
                return;
            }

            if (IsResearchSessionActive())
            {
                return;
            }

            isResearchSessionActive = false;

            if (!IsArtifactProductionActive() &&
                (activeWorkAnimationState == WorkAnimationState.Searching ||
                 activeWorkAnimationState == WorkAnimationState.Reading))
            {
                ClearWorkAnimationState(startIdling: true);
            }
        }

        private void EnsureResearchAnimationPriority()
        {
            if (!IsResearchSessionActive() || IsArtifactProductionActive())
            {
                return;
            }

            var targetState = preferSearchingAnimationDuringResearch
                ? WorkAnimationState.Searching
                : (activeWorkAnimationState == WorkAnimationState.Reading ? WorkAnimationState.Reading : WorkAnimationState.Searching);

            if (activeWorkAnimationState != WorkAnimationState.Searching && activeWorkAnimationState != WorkAnimationState.Reading)
            {
                targetState = preferSearchingAnimationDuringResearch ? WorkAnimationState.Searching : WorkAnimationState.Reading;
            }

            SetWorkAnimationState(targetState);
        }

        private void EnsureActiveWorkAnimationStillPlaying()
        {
            if (!enableWorkAnimations || ModelController == null || activeWorkAnimationState == WorkAnimationState.None)
            {
                return;
            }

            var shouldRefresh = false;

            if (IsArtifactProductionActive() || IsResearchSessionActive())
            {
                shouldRefresh = Time.time - lastWorkAnimationRefreshTime >= workAnimationRefreshIntervalSeconds;
            }

            EnsureCurrentWorkAnimationStillPlaying(shouldRefresh);
        }

        private void EnsureCurrentWorkAnimationStillPlaying(bool forceReplay)
        {
            var animationName = GetAnimationNameForState(activeWorkAnimationState);
            if (string.IsNullOrWhiteSpace(animationName))
            {
                return;
            }

            PlayWorkAnimation(animationName, forceReplay);
        }

        private string GetAnimationNameForState(WorkAnimationState state)
        {
            switch (state)
            {
                case WorkAnimationState.Searching: return searchingAnimationName;
                case WorkAnimationState.Reading: return readingAnimationName;
                case WorkAnimationState.Writing: return writingAnimationName;
                case WorkAnimationState.Typing: return typingAnimationName;
                case WorkAnimationState.Drawing: return drawingAnimationName;
                case WorkAnimationState.Error: return errorAnimationName;
                default: return null;
            }
        }

        private void PlayWorkAnimation(string animationName, bool allowSameAnimationRefresh = false)
        {
            if (!enableWorkAnimations || string.IsNullOrWhiteSpace(animationName) || ModelController == null)
            {
                return;
            }

            if (!ModelController.IsAnimationRegistered(animationName))
            {
                return;
            }

            if (!allowSameAnimationRefresh && currentWorkAnimationName == animationName)
            {
                return;
            }

            ModelController.StopIdling();
            ModelController.Animate(new List<Model.Animation>()
            {
                ModelController.GetRegisteredAnimation(animationName)
            });
            currentWorkAnimationName = animationName;
            lastWorkAnimationRefreshTime = Time.time;
        }

        private void TryPlayErrorWorkAnimation()
        {
            if (string.IsNullOrWhiteSpace(errorAnimationName))
            {
                return;
            }

            activeWorkAnimationState = WorkAnimationState.Error;
            PlayWorkAnimation(errorAnimationName, true);
        }

        private void ClearWorkAnimationState(bool startIdling = false)
        {
            activeWorkAnimationState = WorkAnimationState.None;
            currentWorkAnimationName = null;
            lastWorkAnimationRefreshTime = -999f;

            if (startIdling && ModelController != null)
            {
                ModelController.StartIdling(true);
            }
        }

        private void ResetCurrentWorkAnimation()
        {
            activeWorkAnimationState = WorkAnimationState.None;
            currentWorkAnimationName = null;
            lastWorkAnimationRefreshTime = -999f;
        }

        public async UniTask StopChatAsync(bool continueDialog = false)
        {
            if (continueDialog)
            {
                await DialogProcessor.StopDialog();
            }
            else
            {
                await DialogProcessor.StopDialog(waitForIdling: true);
                Mode = AvatarMode.Idle;
                modeTimer = idleTimeout;
            }
        }

        public void AddProcessingPresentaion(List<Model.Animation> animations, List<FaceExpression> faces)
        {
            ProcessingPresentations.Add(new ProcessingPresentation()
            {
                Animations = animations,
                Faces = faces
            });
        }

        private async UniTask OnErrorAsyncDefault(string text, Dictionary<string, object> payloads, Exception ex, CancellationToken token)
        {
            var errorAnimatedVoiceRequest = new AnimatedVoiceRequest();

            if (!string.IsNullOrEmpty(ErrorVoice))
            {
                errorAnimatedVoiceRequest.AddVoice(ErrorVoice);
            }
            if (!string.IsNullOrEmpty(ErrorFace))
            {
                errorAnimatedVoiceRequest.AddFace(ErrorFace, 5.0f);
            }
            if (!string.IsNullOrEmpty(ErrorAnimationParamKey))
            {
                errorAnimatedVoiceRequest.AddAnimation(ErrorAnimationParamKey, ErrorAnimationParamValue, 5.0f);
            }

            await ModelController.AnimatedSay(errorAnimatedVoiceRequest, token);
        }

        private async UniTask OnSpeechListenerRecognized(string text)
        {
            if (string.IsNullOrEmpty(text) || Mode == AvatarMode.Disabled) return;

            if (!string.IsNullOrEmpty(ExtractCancelWord(text)))
            {
                await StopChatAsync();
            }
            else if (!string.IsNullOrEmpty(ExtractInterruptWord(text)))
            {
                await StopChatAsync(continueDialog: true);
            }
            else if (Mode >= AvatarMode.Conversation)
            {
                _ = DialogProcessor.StartDialogAsync(text, payloads: GetPayloads?.Invoke());
            }
            else if (!string.IsNullOrEmpty(ExtractWakeWord(text)))
            {
                if (OnWakeAsync != null)
                {
                    await OnWakeAsync(text);
                }

                var payloads = GetPayloads?.Invoke();
                if (payloads == null || payloads.Count == 0)
                {
                    payloads = new Dictionary<string, object>();
                }
                payloads["IsWakeword"] = true;
                _ = DialogProcessor.StartDialogAsync(text, payloads: payloads);
            }
        }

        private void OnBargeIn()
        {
            if (!StopResponseOnBargeIn) return;

            if (Mode >= AvatarMode.Conversation && DialogProcessor.Status == DialogProcessor.DialogStatus.Responding)
            {
                _ = StopChatAsync(continueDialog: true);
            }
        }

        public void ChangeSpeechListener(ISpeechListener speechListener)
        {
            SpeechListener.StopListening();
            SpeechListener = speechListener;
            SpeechListener.OnRecognized = OnSpeechListenerRecognized;
            SpeechListener.OnBargeIn = OnBargeIn;
        }

        public class ProcessingPresentation
        {
            public List<Model.Animation> Animations { get; set; } = new List<Model.Animation>();
            public List<FaceExpression> Faces { get; set; }
        }

        [Serializable]
        public class WordWithAllowance
        {
            public string Text;
            public int PrefixAllowance = 4;
            public int SuffixAllowance = 4;
        }
    }
}