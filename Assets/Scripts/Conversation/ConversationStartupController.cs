using UnityEngine;

public class ConversationStartupController : MonoBehaviour
{
    [SerializeField] private ConversationPersistenceConnector persistenceConnector;
    [SerializeField] private ConversationListPanelController conversationListPanel;
    [SerializeField] private bool openListOnStart = true;
    [SerializeField] private bool createConversationIfListIsEmpty = false;
    [SerializeField] private string emptyListConversationTitle = "新しい会話";

    private void Awake()
    {
        if (persistenceConnector == null)
        {
            persistenceConnector = FindObjectOfType<ConversationPersistenceConnector>();
        }

        if (conversationListPanel == null)
        {
            conversationListPanel = FindObjectOfType<ConversationListPanelController>(true);
        }
    }

    private void Start()
    {
        if (persistenceConnector == null)
        {
            Debug.LogError("ConversationStartupController: ConversationPersistenceConnector が見つかりません。");
            return;
        }

        if (conversationListPanel == null)
        {
            Debug.LogError("ConversationStartupController: ConversationListPanelController が見つかりません。");
            return;
        }

        conversationListPanel.Initialize(persistenceConnector);

        var conversations = persistenceConnector.ListConversations();
        if ((conversations == null || conversations.Count == 0) && createConversationIfListIsEmpty)
        {
            persistenceConnector.StartNewConversation(emptyListConversationTitle);
            conversationListPanel.Refresh();
            conversationListPanel.Hide();
            return;
        }

        if (openListOnStart)
        {
            conversationListPanel.Show();
        }
        else
        {
            conversationListPanel.Hide();
        }
    }

    public void OpenConversationList()
    {
        if (conversationListPanel == null)
        {
            return;
        }

        conversationListPanel.Show();
    }
}
