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
        private Action<global::ObservationEvent> observationHandler;

        private enum WorkAnimationState
        {
            None,
            Searching,
            Reading,
            Writing,
            Typing,
            Drawing,
            Confirming,
            Error,
        }

        private WorkAnimationState activeWorkAnimationState = WorkAnimationState.None;
        private string currentWorkAnimationName;
        private string currentArtifactType;
        private object currentStreamingSession;
        private string activeStreamArtifactType;
        [SerializeField] private float researchSessionGraceSeconds = 8.0f;
        [SerializeField] private float workAnimationRefreshIntervalSeconds = 1.25f;
        [SerializeField] private bool preferSearchingAnimationDuringResearch = false;
        private Action<string> activityLogResearchCompletedHandler;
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
            TrySubscribeObservationHub();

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
            var safeContent = content ?? string.Empty;

            switch (normalizedType)
            {
                case "search_query":
                case "search_started":
                    if (!IsArtifactProductionActive() || !prioritizeArtifactProductionOverPageReading)
                    {
                        ActivityLogPresenter.AppendSearchStartedLog(safeContent);
                    }
                    break;
                case "search_queries":
                    ActivityLogPresenter.AppendSearchQueriesLog(ParsePipeSeparatedValues(safeContent));
                    break;
                case "search_results":
                    ActivityLogPresenter.AppendSearchResultsLog(safeContent);
                    break;
                case "search_result_count":
                case "search_results_count":
                    var countInfo = ParseQueryAndCount(safeContent);
                    ActivityLogPresenter.AppendSearchResultsCountLog(countInfo.query, countInfo.count);
                    break;
                case "search_action":
                    var actionInfo = ParseActionAndDetail(safeContent);
                    ActivityLogPresenter.AppendSearchActionLog(actionInfo.action, actionInfo.detail);
                    break;
                case "open_url":
                case "url_opened":
                case "page_opened":
                    if (!IsArtifactProductionActive() || allowTemporaryReadingDuringArtifactProduction || !prioritizeArtifactProductionOverPageReading)
                    {
                        ActivityLogPresenter.AppendUrlLog(safeContent);
                    }
                    break;
                case "page_reading":
                case "url_reading":
                case "page_confirming":
                    ActivityLogPresenter.AppendPageReadingLog(safeContent);
                    break;
                case "comparison":
                case "research_comparison":
                    ActivityLogPresenter.AppendComparisonLog(safeContent);
                    break;
                case "summary":
                case "research_summary":
                    if (!IsArtifactProductionActive())
                    {
                        ActivityLogPresenter.AppendSummaryLog(safeContent);
                    }
                    break;
                case "research_complete":
                case "research_completed":
                    ActivityLogPresenter.AppendResearchCompletedLog(safeContent);
                    break;
                case "writing":
                case "document_writing":
                    ActivityLogPresenter.AppendWritingLog(safeContent);
                    break;
                case "typing":
                case "code_writing":
                    ActivityLogPresenter.AppendTypingLog(safeContent);
                    break;
                case "drawing":
                case "app_building":
                    ActivityLogPresenter.AppendDrawingLog(safeContent);
                    break;
                case "plan":
                    ActivityLogPresenter.AppendLog($"計画: {safeContent}");
                    if (!IsArtifactProductionActive())
                    {
                        ActivityLogPresenter.SetStatus("作業中");
                    }
                    break;
                default:
                    ActivityLogPresenter.AppendLog($"作業: {safeContent}");
                    if (!IsArtifactProductionActive())
                    {
                        ActivityLogPresenter.SetStatus("作業中");
                    }
                    break;
            }
        }

        private (string query, int count) ParseQueryAndCount(string content)
        {
            if (string.IsNullOrWhiteSpace(content))
            {
                return (string.Empty, 0);
            }

            var parts = content.Split(new[] { "||" }, StringSplitOptions.None);
            if (parts.Length >= 2 && int.TryParse(parts[1], out var parsedCount))
            {
                return (parts[0].Trim(), parsedCount);
            }

            return (content.Trim(), 0);
        }

        private (string action, string detail) ParseActionAndDetail(string content)
        {
            if (string.IsNullOrWhiteSpace(content))
            {
                return (string.Empty, string.Empty);
            }

            var parts = content.Split(new[] { "||" }, 2, StringSplitOptions.None);
            if (parts.Length == 2)
            {
                return (parts[0].Trim(), parts[1].Trim());
            }

            return (string.Empty, content.Trim());
        }

        private IReadOnlyList<string> ParsePipeSeparatedValues(string content)
        {
            if (string.IsNullOrWhiteSpace(content))
            {
                return new List<string>();
            }

            var values = new List<string>();
            var parts = content.Split(new[] { "||" }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var part in parts)
            {
                if (!string.IsNullOrWhiteSpace(part))
                {
                    values.Add(part.Trim());
                }
            }

            return values;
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
            TryUnsubscribeObservationHub();
        }

        private void TrySubscribeObservationHub()
        {
            observationHandler = HandleObservation;
            global::ObservationHub.GlobalObservationPublished += observationHandler;
        }

        private void TryUnsubscribeObservationHub()
        {
            if (observationHandler != null)
            {
                global::ObservationHub.GlobalObservationPublished -= observationHandler;
                observationHandler = null;
            }
        }

        private void HandleObservation(global::ObservationEvent observation)
        {
            if (observation == null)
            {
                return;
            }

            switch (observation.Kind)
            {
                case global::ObservationEvent.EventKind.SearchStarted:
                case global::ObservationEvent.EventKind.SearchResults:
                case global::ObservationEvent.EventKind.SearchAction:
                    MarkResearchActivity(WorkAnimationState.Searching);
                    if (!IsArtifactProductionActive() || !prioritizeArtifactProductionOverPageReading)
                    {
                        SetWorkAnimationState(WorkAnimationState.Searching, forceReplay: true);
                    }
                    break;

                case global::ObservationEvent.EventKind.PageOpened:
                case global::ObservationEvent.EventKind.PageReading:
                case global::ObservationEvent.EventKind.FileReferenced:
                case global::ObservationEvent.EventKind.ReasoningSummary:
                    MarkResearchActivity(WorkAnimationState.Reading);
                    if (!IsArtifactProductionActive() || allowTemporaryReadingDuringArtifactProduction)
                    {
                        SetWorkAnimationState(WorkAnimationState.Reading, forceReplay: true);
                    }
                    break;

                case global::ObservationEvent.EventKind.Writing:
                    EndResearchSession(resetToIdleState: false);
                    SetWorkAnimationState(WorkAnimationState.Writing, forceReplay: true);
                    break;

                case global::ObservationEvent.EventKind.Coding:
                    EndResearchSession(resetToIdleState: false);
                    SetWorkAnimationState(WorkAnimationState.Typing, forceReplay: true);
                    break;

                case global::ObservationEvent.EventKind.AppBuilding:
                    EndResearchSession(resetToIdleState: false);
                    SetWorkAnimationState(WorkAnimationState.Drawing, forceReplay: true);
                    break;

                case global::ObservationEvent.EventKind.ClarificationRequested:
                case global::ObservationEvent.EventKind.AlignmentUpdated:
                    SetWorkAnimationState(WorkAnimationState.Confirming, forceReplay: true);
                    break;

                case global::ObservationEvent.EventKind.Error:
                    TryPlayErrorWorkAnimation();
                    break;
            }
        }

        private void TrySubscribeActivityLogPresenter()
        {
            if (ActivityLogPresenter == null)
            {
                return;
            }

            activityLogSearchHandler = _ =>
            {
                MarkResearchActivity();
                if (!IsArtifactProductionActive() || !prioritizeArtifactProductionOverPageReading)
                {
                    SetWorkAnimationState(WorkAnimationState.Searching);
                }
            };
            activityLogUrlHandler = _ =>
            {
                MarkResearchActivity();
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
                MarkResearchActivity();
                if (!IsArtifactProductionActive())
                {
                    SetWorkAnimationState(WorkAnimationState.Reading);
                }
            };
            activityLogWritingHandler = _ =>
            {
                EndResearchSession(resetToIdleState: false);
                SetWorkAnimationState(WorkAnimationState.Writing);
            };
            activityLogTypingHandler = _ =>
            {
                EndResearchSession(resetToIdleState: false);
                SetWorkAnimationState(WorkAnimationState.Typing);
            };
            activityLogDrawingHandler = _ =>
            {
                EndResearchSession(resetToIdleState: false);
                SetWorkAnimationState(WorkAnimationState.Drawing);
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
                case WorkAnimationState.Confirming: return readingAnimationName;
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
        [SerializeField] private bool preferSearchingAnimationDuringResearch = false;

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
        private Action<global::ObservationEvent> observationHandler;

        private enum WorkAnimationState
        {
            None,
            Searching,
            Reading,
            Writing,
            Typing,
            Drawing,
            Confirming,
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
        private WorkAnimationState lastResearchWorkAnimationState = WorkAnimationState.Searching;
        private CancellationTokenSource characterMessageCancellationTokenSource;

        private void Awake()
        {
            MicrophoneManager = MicrophoneManager ?? gameObject.GetComponent<IMicrophoneManager>();
            ModelController = ModelController ?? gameObject.GetComponent<ModelController>();
            DialogProcessor = DialogProcessor ?? gameObject.GetComponent<DialogProcessor>();
            LLMContentProcessor = LLMContentProcessor ?? gameObject.GetComponent<LLMContentProcessor>();
            ActivityLogPresenter = ActivityLogPresenter ?? gameObject.GetComponent<AgentActivityLogPresenter>();

            TrySubscribeActivityLogPresenter();
            TrySubscribeObservationHub();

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
                    EndResearchSession(resetToIdleState: false);
                    if (activeWorkAnimationState == WorkAnimationState.Searching ||
                        activeWorkAnimationState == WorkAnimationState.Reading)
                    {
                        ClearWorkAnimationState(startIdling: false);
                    }
                    ActivityLogPresenter?.SetStatus("話しています");
                }

                if (!string.IsNullOrEmpty(voice.Text) && CharacterMessageWindow != null)
                {
                    if (voice.PreGap > 0)
                    {
                        await UniTask.Delay((int)(voice.PreGap * 1000), cancellationToken: token);
                    }

                    CancelCharacterMessageDisplay();
                    characterMessageCancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(token);
                    ShowCharacterMessageAsync(voice.Text, characterMessageCancellationTokenSource.Token).Forget();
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
                HideCharacterMessageWindow();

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

                HideCharacterMessageWindow();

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
                HideCharacterMessageWindow();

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
            CancelCharacterMessageDisplay();
            TryUnsubscribeActivityLogPresenter();
            TryUnsubscribeObservationHub();
        }

        private async UniTaskVoid ShowCharacterMessageAsync(string text, CancellationToken token)
        {
            try
            {
                await CharacterMessageWindow.ShowMessageAsync(text, token);
            }
            catch (OperationCanceledException)
            {
                // Expected when the next spoken chunk replaces the current message.
            }
        }

        private void HideCharacterMessageWindow()
        {
            CancelCharacterMessageDisplay();
            CharacterMessageWindow?.Hide();
        }

        private void CancelCharacterMessageDisplay()
        {
            if (characterMessageCancellationTokenSource == null)
            {
                return;
            }

            characterMessageCancellationTokenSource.Cancel();
            characterMessageCancellationTokenSource.Dispose();
            characterMessageCancellationTokenSource = null;
        }

        private void TrySubscribeObservationHub()
        {
            observationHandler = HandleObservation;
            global::ObservationHub.GlobalObservationPublished += observationHandler;
        }

        private void TryUnsubscribeObservationHub()
        {
            if (observationHandler != null)
            {
                global::ObservationHub.GlobalObservationPublished -= observationHandler;
                observationHandler = null;
            }
        }

        private void HandleObservation(global::ObservationEvent observation)
        {
            if (observation == null)
            {
                return;
            }

            switch (observation.Kind)
            {
                case global::ObservationEvent.EventKind.SearchStarted:
                case global::ObservationEvent.EventKind.SearchAction:
                    MarkResearchActivity(WorkAnimationState.Searching);
                    if (!IsArtifactProductionActive() || !prioritizeArtifactProductionOverPageReading)
                    {
                        SetWorkAnimationState(WorkAnimationState.Searching, forceReplay: true);
                    }
                    break;

                case global::ObservationEvent.EventKind.SearchResults:
                case global::ObservationEvent.EventKind.PageOpened:
                case global::ObservationEvent.EventKind.PageReading:
                case global::ObservationEvent.EventKind.FileReferenced:
                case global::ObservationEvent.EventKind.ReasoningSummary:
                    MarkResearchActivity(WorkAnimationState.Reading);
                    if (!IsArtifactProductionActive() || allowTemporaryReadingDuringArtifactProduction)
                    {
                        SetWorkAnimationState(WorkAnimationState.Reading, forceReplay: true);
                    }
                    break;

                case global::ObservationEvent.EventKind.Writing:
                    EndResearchSession(resetToIdleState: false);
                    SetWorkAnimationState(WorkAnimationState.Writing, forceReplay: true);
                    break;

                case global::ObservationEvent.EventKind.Coding:
                    EndResearchSession(resetToIdleState: false);
                    SetWorkAnimationState(WorkAnimationState.Typing, forceReplay: true);
                    break;

                case global::ObservationEvent.EventKind.AppBuilding:
                    EndResearchSession(resetToIdleState: false);
                    SetWorkAnimationState(WorkAnimationState.Drawing, forceReplay: true);
                    break;

                case global::ObservationEvent.EventKind.ClarificationRequested:
                case global::ObservationEvent.EventKind.AlignmentUpdated:
                    SetWorkAnimationState(WorkAnimationState.Confirming, forceReplay: true);
                    break;

                case global::ObservationEvent.EventKind.Error:
                    TryPlayErrorWorkAnimation();
                    break;
            }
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

        private void MarkResearchActivity(WorkAnimationState preferredState = WorkAnimationState.Searching)
        {
            isResearchSessionActive = true;
            lastResearchActivityTime = Time.time;
            if (preferredState == WorkAnimationState.Searching || preferredState == WorkAnimationState.Reading)
            {
                lastResearchWorkAnimationState = preferredState;
            }
        }

        private void EndResearchSession(bool resetToIdleState)
        {
            isResearchSessionActive = false;
            lastResearchActivityTime = -999f;
            lastResearchWorkAnimationState = WorkAnimationState.Searching;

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
                : lastResearchWorkAnimationState;

            if (targetState != WorkAnimationState.Searching && targetState != WorkAnimationState.Reading)
            {
                targetState = preferSearchingAnimationDuringResearch ? WorkAnimationState.Searching : WorkAnimationState.Reading;
            }

            SetWorkAnimationState(targetState, forceReplay: true);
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
                case WorkAnimationState.Confirming: return readingAnimationName;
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
