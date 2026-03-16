using UnityEngine;

public abstract class ArtifactWindowBase : MonoBehaviour
{
    protected ArtifactManager owner;
    protected ArtifactData artifactData;

    public ArtifactManager Owner => owner;
    public ArtifactData Data => artifactData;

    public virtual void SetOwner(ArtifactManager artifactManager)
    {
        owner = artifactManager;
    }

    public virtual void SetData(ArtifactData data)
    {
        artifactData = data;
        RefreshView();
    }

    protected abstract void RefreshView();

    public virtual void CloseWindow()
    {
        if (owner != null)
        {
            owner.RemoveWindow(this);
        }
        else
        {
            Destroy(gameObject);
        }
    }
}
