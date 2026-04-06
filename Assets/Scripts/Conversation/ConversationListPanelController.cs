using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class ConversationListPanelController : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private ConversationPersistenceConnector persistenceConnector;
    [SerializeField] private Transform listRoot;
    [SerializeField] private ConversationListItemView listItemPrefab;
    [SerializeField] private GameObject panelRoot;
    [SerializeField] private Button newConversationButton;
    [SerializeField] private Button refreshButton;
    [SerializeField] private Button closeButton;
    [SerializeField] private TMP_Text currentConversationTitleText;
    [SerializeField] private TMP_Text emptyStateText;

    [Header("Behavior")]
    [SerializeField] private bool hidePanelAfterSelection = true;
    [SerializeField] private string newConversationTitle = "新しい会話";

    private readonly List<ConversationListItemView> spawnedItems = new List<ConversationListItemView>();
    private bool isInitialized;

    public void Initialize(ConversationPersistenceConnector connector)
    {
        if (isInitialized)
        {
            if (persistenceConnector != null)
            {
                persistenceConnector.OnConversationChanged -= HandleConversationChanged;
            }
        }

        persistenceConnector = connector;

        if (newConversationButton != null)
        {
            newConversationButton.onClick.RemoveListener(HandleCreateNewConversation);
            newConversationButton.onClick.AddListener(HandleCreateNewConversation);
        }

        if (refreshButton != null)
        {
            refreshButton.onClick.RemoveListener(Refresh);
            refreshButton.onClick.AddListener(Refresh);
        }

        if (closeButton != null)
        {
            closeButton.onClick.RemoveListener(Hide);
            closeButton.onClick.AddListener(Hide);
        }

        if (persistenceConnector != null)
        {
            persistenceConnector.OnConversationChanged += HandleConversationChanged;
            HandleConversationChanged(persistenceConnector.GetCurrentConversation());
        }

        isInitialized = true;
        Refresh();
    }

    public void Refresh()
    {
        ClearItems();

        if (persistenceConnector == null)
        {
            Debug.LogError("ConversationListPanelController: persistenceConnector is null.");
            SetEmptyState(true, "ConversationPersistenceConnector が未設定です。");
            return;
        }

        if (listRoot == null || listItemPrefab == null)
        {
            Debug.LogError("ConversationListPanelController: listRoot または listItemPrefab が未設定です。");
            SetEmptyState(true, "一覧UIの参照が不足しています。");
            return;
        }

        var conversations = persistenceConnector.ListConversations();
        if (conversations == null || conversations.Count == 0)
        {
            SetEmptyState(true, "保存済みの会話はまだありません。");
            return;
        }

        SetEmptyState(false, string.Empty);

        foreach (var entry in conversations)
        {
            var item = Instantiate(listItemPrefab, listRoot);
            item.Bind(
                entry,
                HandleOpenConversation,
                HandleDeleteConversation,
                IsCurrentConversation(entry.conversationId));
            spawnedItems.Add(item);
        }
    }

    public void Show()
    {
        Refresh();

        if (panelRoot != null)
        {
            panelRoot.SetActive(true);
        }
        else
        {
            gameObject.SetActive(true);
        }
    }

    public void Hide()
    {
        if (panelRoot != null)
        {
            panelRoot.SetActive(false);
        }
        else
        {
            gameObject.SetActive(false);
        }
    }

    private void HandleCreateNewConversation()
    {
        if (persistenceConnector == null)
        {
            return;
        }

        persistenceConnector.StartNewConversation(newConversationTitle);
        Refresh();

        if (hidePanelAfterSelection)
        {
            Hide();
        }
    }

    private void HandleOpenConversation(string conversationId)
    {
        if (persistenceConnector == null)
        {
            return;
        }

        persistenceConnector.LoadConversation(conversationId);
        Refresh();

        if (hidePanelAfterSelection)
        {
            Hide();
        }
    }

    private void HandleDeleteConversation(string conversationId)
    {
        if (persistenceConnector == null)
        {
            return;
        }

        persistenceConnector.DeleteConversation(conversationId);
        Refresh();
    }

    private void HandleConversationChanged(ConversationRecord conversation)
    {
        if (currentConversationTitleText == null)
        {
            return;
        }

        currentConversationTitleText.text = conversation == null || string.IsNullOrWhiteSpace(conversation.title)
            ? "現在の会話: なし"
            : $"現在の会話: {conversation.title}";
    }

    private bool IsCurrentConversation(string conversationId)
    {
        var currentConversation = persistenceConnector?.GetCurrentConversation();
        return currentConversation != null && currentConversation.conversationId == conversationId;
    }

    private void SetEmptyState(bool visible, string message)
    {
        if (emptyStateText != null)
        {
            emptyStateText.gameObject.SetActive(visible);
            emptyStateText.text = message;
        }
    }

    private void ClearItems()
    {
        foreach (var item in spawnedItems)
        {
            if (item != null)
            {
                Destroy(item.gameObject);
            }
        }

        spawnedItems.Clear();
    }
}
