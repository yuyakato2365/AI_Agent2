/*
using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class ConversationListItemView : MonoBehaviour
{
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text updatedAtText;
    [SerializeField] private TMP_Text previewText;
    [SerializeField] private TMP_Text selectedStateText;
    [SerializeField] private Button openButton;
    [SerializeField] private Button deleteButton;

    private string conversationId;
    private Action<string> openCallback;
    private Action<string> deleteCallback;

    public void Bind(
        ConversationIndexEntry entry,
        Action<string> onOpen,
        Action<string> onDelete,
        bool isCurrentConversation)
    {
        conversationId = entry.conversationId;
        openCallback = onOpen;
        deleteCallback = onDelete;

        if (titleText != null)
        {
            titleText.text = string.IsNullOrWhiteSpace(entry.title) ? "新しい会話" : entry.title;
        }

        if (updatedAtText != null)
        {
            updatedAtText.text = FormatUpdatedAt(entry.updatedAt);
        }

        if (previewText != null)
        {
            previewText.text = string.IsNullOrWhiteSpace(entry.lastMessagePreview)
                ? "(メッセージなし)"
                : entry.lastMessagePreview;
        }

        if (selectedStateText != null)
        {
            selectedStateText.gameObject.SetActive(isCurrentConversation);
            selectedStateText.text = isCurrentConversation ? "現在開いています" : string.Empty;
        }

        if (openButton != null)
        {
            openButton.onClick.RemoveListener(HandleOpenClicked);
            openButton.onClick.AddListener(HandleOpenClicked);
        }

        if (deleteButton != null)
        {
            deleteButton.onClick.RemoveListener(HandleDeleteClicked);
            deleteButton.onClick.AddListener(HandleDeleteClicked);
        }
    }

    private void HandleOpenClicked()
    {
        openCallback?.Invoke(conversationId);
    }

    private void HandleDeleteClicked()
    {
        deleteCallback?.Invoke(conversationId);
    }

    private string FormatUpdatedAt(string updatedAt)
    {
        if (string.IsNullOrWhiteSpace(updatedAt))
        {
            return "更新日時: 不明";
        }

        if (DateTimeOffset.TryParse(updatedAt, out var parsed))
        {
            return $"更新日時: {parsed.LocalDateTime:yyyy/MM/dd HH:mm}";
        }

        return $"更新日時: {updatedAt}";
    }
}
*/

using System;
using UnityEngine;
using UnityEngine.UI;

public class ConversationListItemView : MonoBehaviour
{
    [SerializeField] private Text titleText;
    [SerializeField] private Text updatedAtText;
    [SerializeField] private Text previewText;
    [SerializeField] private Text selectedStateText;
    [SerializeField] private Button openButton;
    [SerializeField] private Button deleteButton;

    private string conversationId;
    private Action<string> openCallback;
    private Action<string> deleteCallback;

    public void Bind(
        ConversationIndexEntry entry,
        Action<string> onOpen,
        Action<string> onDelete,
        bool isCurrentConversation)
    {
        conversationId = entry.conversationId;
        openCallback = onOpen;
        deleteCallback = onDelete;

        if (titleText != null)
        {
            titleText.text = string.IsNullOrWhiteSpace(entry.title) ? "新しい会話" : entry.title;
        }

        if (updatedAtText != null)
        {
            updatedAtText.text = FormatUpdatedAt(entry.updatedAt);
        }

        if (previewText != null)
        {
            previewText.text = string.IsNullOrWhiteSpace(entry.lastMessagePreview)
                ? "(メッセージなし)"
                : entry.lastMessagePreview;
        }

        if (selectedStateText != null)
        {
            selectedStateText.gameObject.SetActive(isCurrentConversation);
            selectedStateText.text = isCurrentConversation ? "現在開いています" : string.Empty;
        }

        if (openButton != null)
        {
            openButton.onClick.RemoveListener(HandleOpenClicked);
            openButton.onClick.AddListener(HandleOpenClicked);
        }

        if (deleteButton != null)
        {
            deleteButton.onClick.RemoveListener(HandleDeleteClicked);
            deleteButton.onClick.AddListener(HandleDeleteClicked);
        }
    }

    private void HandleOpenClicked()
    {
        openCallback?.Invoke(conversationId);
    }

    private void HandleDeleteClicked()
    {
        deleteCallback?.Invoke(conversationId);
    }

    private string FormatUpdatedAt(string updatedAt)
    {
        if (string.IsNullOrWhiteSpace(updatedAt))
        {
            return "更新日時: 不明";
        }

        if (DateTimeOffset.TryParse(updatedAt, out var parsed))
        {
            return $"更新日時: {parsed.LocalDateTime:yyyy/MM/dd HH:mm}";
        }

        return $"更新日時: {updatedAt}";
    }
}