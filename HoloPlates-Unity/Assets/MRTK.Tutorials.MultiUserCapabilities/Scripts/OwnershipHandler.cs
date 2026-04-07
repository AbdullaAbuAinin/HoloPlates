using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using MixedReality.Toolkit;

namespace MRTK.Tutorials.MultiUserCapabilities
{
    [RequireComponent(typeof(PhotonView), typeof(GenericNetSync), typeof(Collider))]
    public class OwnershipHandler : MonoBehaviourPun, IPunOwnershipCallbacks
    {
        private StatefulInteractable interactable;

        private void Awake()
        {
            interactable = GetComponent<StatefulInteractable>();
        }

        private void OnEnable()
        {
            PhotonNetwork.AddCallbackTarget(this);

            if (interactable != null)
            {
                interactable.selectEntered.AddListener(OnSelectEntered);
            }
        }

        private void OnDisable()
        {
            if (interactable != null)
            {
                interactable.selectEntered.RemoveListener(OnSelectEntered);
            }

            PhotonNetwork.RemoveCallbackTarget(this);
        }

        private void OnSelectEntered(SelectEnterEventArgs args)
        {
            photonView.RequestOwnership();
        }

        public void OnOwnershipRequest(PhotonView targetView, Player requestingPlayer)
        {
            if (targetView == photonView)
            {
                targetView.TransferOwnership(requestingPlayer);
            }
        }

        public void OnOwnershipTransfered(PhotonView targetView, Player previousOwner)
        {
        }

        public void OnOwnershipTransferFailed(PhotonView targetView, Player senderOfFailedRequest)
        {
        }

        private void TransferControl(Player idPlayer)
        {
            if (photonView.IsMine)
            {
                photonView.TransferOwnership(idPlayer);
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (photonView != null)
            {
                photonView.RequestOwnership();
            }
        }

        public void RequestOwnership()
        {
            photonView.RequestOwnership();
        }
    }
}