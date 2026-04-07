using UnityEngine;
using MixedReality.Toolkit.UX;

public class DialogExample : MonoBehaviour
{
    public DialogPool DialogPool;

    protected virtual void Awake()
    {
        if (DialogPool == null)
        {
            DialogPool = GetComponent<DialogPool>();
        }
    }
    public void showDialog()
    {
        IDialog dialog = DialogPool.Get()
            .SetHeader("Lubrication")
            .SetBody("Relubrication-free SKF roller bearing units are factory-greased with a premium long-life grease (designation GEF).")
            .SetPositive("Hide", (args) => Debug.Log("Code-driven dialog says " + args.ButtonType));
        dialog.Show();
    }
}
