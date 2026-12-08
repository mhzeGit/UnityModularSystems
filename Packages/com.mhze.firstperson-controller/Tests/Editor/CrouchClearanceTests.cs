using MHZE.FirstPersonController;
using NUnit.Framework;
using UnityEngine;

/// <summary>Tests standing beneath a tunnel with a shared floor and ceiling mesh.</summary>
public class CrouchClearanceTests
{
    [Test]
    public void StaysCrouchedUntilCapsuleClearsTunnelLip()
    {
        Vector3 origin = new Vector3(300f, 200f, 300f);
        var player = new GameObject("Player");
        var tunnel = new GameObject("Tunnel");
        var settings = ScriptableObject.CreateInstance<FPCSettings>();
        var mesh = new Mesh();
        try
        {
            settings.standHeight = 1.5f;
            settings.crouchHeight = 0.6f;
            player.transform.position = origin + Vector3.up * 0.05f;
            tunnel.transform.position = origin;
            mesh.vertices = new[]
            {
                new Vector3(-1, 0, -2), new Vector3(-1, 0, 2),
                new Vector3(1, 0, -2), new Vector3(1, 0, 2),
                new Vector3(-1, 1, -2), new Vector3(-1, 1, 2),
                new Vector3(1, 1, -2), new Vector3(1, 1, 2)
            };
            mesh.triangles = new[] { 0, 1, 2, 1, 3, 2, 4, 6, 5, 5, 6, 7 };
            tunnel.AddComponent<MeshCollider>().sharedMesh = mesh;
            var capsule = player.AddComponent<CharacterController>();
            capsule.radius = 0.3f;
            var movement = new FPCMovement(new CharacterDriver(capsule, settings), settings);
            movement.SetCrouch(true);
            Physics.SyncTransforms();

            movement.SetCrouch(false);
            Assert.That(movement.IsCrouching, Is.True, "Under the tunnel ceiling");

            player.transform.position += Vector3.forward * 2.1f;
            Physics.SyncTransforms();
            movement.SetCrouch(false);
            Assert.That(movement.IsCrouching, Is.True, "The back of the capsule is still under the lip");

            player.transform.position += Vector3.forward * 0.3f;
            Physics.SyncTransforms();
            movement.SetCrouch(false);
            Assert.That(movement.IsCrouching, Is.False, "The whole capsule has cleared the lip");
        }
        finally
        {
            Object.DestroyImmediate(player);
            Object.DestroyImmediate(tunnel);
            Object.DestroyImmediate(mesh);
            Object.DestroyImmediate(settings);
        }
    }
}
