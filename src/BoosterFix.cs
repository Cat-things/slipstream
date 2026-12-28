using HarmonyLib;
using Photon.Pun;
using UnityEngine;

namespace FrictionModKit
{
    /// <summary>
    /// Offline, the game assumes everything touching a booster is a player and throws
    /// a null reference for loose objects. Launch them the way online matches do.
    /// </summary>
    [HarmonyPatch(typeof(Booster), "OnCollisionEnter")]
    internal static class BoosterFixPatch
    {
        private static bool Prefix(Booster __instance, Collision collision)
        {
            if (!Plugin.BoosterFix.Value || PhotonNetwork.InRoom) return true;
            var body = collision.gameObject.GetComponent<Rigidbody>();
            if (body == null || collision.gameObject.GetComponent<MovementOFFLINE>() != null
                || Object.FindObjectOfType<NewMovement>() != null) return true;
            if (__instance.onlyTop && body.transform.position.y < __instance.transform.position.y) return false;

            body.velocity = new Vector3(body.velocity.x, 0f, body.velocity.z);
            body.AddForce(Vector3.up * __instance.force, ForceMode.Impulse);
            return false;
        }
    }
}
