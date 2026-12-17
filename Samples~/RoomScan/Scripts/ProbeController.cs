using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using HoloDemo;
using HoloDemo.Rooms;
using Microsoft.MixedReality.OpenXR;
using MixedReality.Toolkit.SpatialManipulation;
using TMPro;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace EnvironmentProbe
{
    /// <summary>
    /// Headset test for the environment tool. It answers four questions on the real device: do
    /// anchors come back after a restart, do they survive an app update, can another app import
    /// them from a file, and how good is the detailed room mesh. Everything is logged to LocalState.
    /// </summary>
    public class ProbeController : MonoBehaviour
    {
        private const string LogFile = "probe-log.txt";
        private const float StartupTimeoutSeconds = 20f;
        private const float ConfirmSeconds = 4f;

        [SerializeField]
        private ARAnchorManager anchorManager;

        [SerializeField]
        private ARMeshManager meshManager;

        [SerializeField]
        private SpatialMeshVisibility meshVisibility;

        [SerializeField]
        private ProbeMarker markerPrefab;

        [SerializeField]
        private TMP_Text statusLabel;

        [SerializeField]
        private SolverHandler panelSolver;

        private readonly List<ProbeMarker> markers = new List<ProbeMarker>();

        // Anchors requested from the store or a file that AR Foundation has not reported yet.
        private readonly Dictionary<TrackableId, (string Name, MarkerState State)> pending =
            new Dictionary<TrackableId, (string, MarkerState)>();

        private ProbeLog log;
        private XRAnchorStore store;
        private string app;
        private bool busy;
        private bool meshShown = true;
        private float confirmDeleteUntil;
        private float confirmExportUntil;
        private float nextRefresh;

        private static string DataPath(string file) => Path.Combine(Application.persistentDataPath, file);

        private async void Start()
        {
            app = DescribeApp();
            log = new ProbeLog(DataPath(LogFile));
            log.Add($"--- Start: {app}, {DateTime.Now:yyyy-MM-dd HH:mm}");
            meshVisibility.Show();

            try
            {
                await ConnectAsync();
            }
            catch (Exception exception)
            {
                log.Add($"Start failed: {exception.Message}");
                Debug.LogException(exception);
            }
        }

        private async Task ConnectAsync()
        {
            float deadline = Time.realtimeSinceStartup + StartupTimeoutSeconds;
            while (anchorManager.subsystem == null || !anchorManager.subsystem.running
                   || ARSession.state < ARSessionState.SessionTracking)
            {
                if (Time.realtimeSinceStartup > deadline)
                {
                    log.Add("No anchor support here. Run this on the headset.");
                    return;
                }
                await Awaitable.NextFrameAsync(destroyCancellationToken);
            }

            bool fine = MeshSettings.TrySetMeshComputeSettings(new MeshComputeSettings
            {
                VisualMeshLevelOfDetail = VisualMeshLevelOfDetail.Fine,
                MeshComputeConsistency = MeshComputeConsistency.ConsistentSnapshotComplete,
            });
            log.Add(fine ? "Mesh detail: fine" : "Mesh detail: request refused");

            store = await XRAnchorStore.LoadAnchorStoreAsync(anchorManager.subsystem);
            if (store == null)
            {
                log.Add("Anchor store unavailable");
                return;
            }

            List<string> names = store.PersistedAnchorNames.ToList();
            log.Add($"{names.Count} anchor(s) saved on this headset by this app");
            foreach (string anchorName in names)
            {
                TrackableId id = store.LoadAnchor(anchorName);
                if (id == TrackableId.invalidId)
                {
                    log.Add($"{anchorName}: could not be loaded");
                    continue;
                }
                pending[id] = (anchorName, MarkerState.Restored);
            }
        }

        private void Update()
        {
            ShowLoadedAnchors();

            bool changed = false;
            foreach (ProbeMarker marker in markers)
            {
                if (marker.TryGetTrackingChange(out string change))
                {
                    log.Add(change);
                    changed = true;
                }
                if (marker.NeedsSaving && marker.IsTracked)
                {
                    marker.NeedsSaving = false;
                    bool saved = store.TryPersistAnchor(marker.Anchor.trackableId, marker.Id);
                    log.Add($"{marker.Id}: imported anchor {(saved ? "saved" : "NOT saved")} on this headset");
                }
            }
            if (changed && markers.All(marker => marker.IsTracked))
            {
                LogDistances();
            }

            if (Time.unscaledTime >= nextRefresh)
            {
                nextRefresh = Time.unscaledTime + 0.5f;
                RefreshStatus();
            }
        }

        private void ShowLoadedAnchors()
        {
            if (pending.Count == 0)
            {
                return;
            }

            foreach (TrackableId id in pending.Keys.ToList())
            {
                ARAnchor anchor = anchorManager.GetAnchor(id);
                if (anchor == null)
                {
                    continue;
                }

                (string anchorName, MarkerState state) = pending[id];
                pending.Remove(id);

                ProbeMarker marker = Instantiate(markerPrefab);
                marker.Initialise(anchorName, state);
                marker.Attach(anchor);
                marker.NeedsSaving = state == MarkerState.Imported;
                markers.Add(marker);
                log.Add($"{anchorName}: loaded, waiting for the headset to locate it");
            }
        }

        public void NewMarker()
        {
            Transform head = Camera.main.transform;
            Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            forward = forward.sqrMagnitude < 0.01f ? Vector3.forward : forward.normalized;

            ProbeMarker marker = Instantiate(markerPrefab,
                head.position + forward * 0.45f + Vector3.down * 0.3f,
                Quaternion.LookRotation(forward, Vector3.up));
            IEnumerable<string> used = markers.Select(m => m.Id)
                .Concat(pending.Values.Select(p => p.Name))
                .Concat(store != null ? store.PersistedAnchorNames : Enumerable.Empty<string>());
            int next = used.Select(Number).Where(n => n < int.MaxValue).DefaultIfEmpty(0).Max() + 1;
            marker.Initialise("P" + next, MarkerState.New);
            markers.Add(marker);
        }

        // Markers are called P1, P2... so that "P2" sorts before "P10".
        private static int Number(string id) =>
            id.StartsWith("P", StringComparison.Ordinal) && int.TryParse(id.Substring(1), out int number)
                ? number
                : int.MaxValue;

        public void SaveAnchors() => Run("Save anchors", async () =>
        {
            int saved = 0;
            foreach (ProbeMarker marker in markers.Where(m => m.Anchor == null).ToList())
            {
                var result = await anchorManager.TryAddAnchorAsync(
                    new Pose(marker.transform.position, marker.transform.rotation));
                if (!result.status.IsSuccess())
                {
                    log.Add($"{marker.Id}: anchor not created");
                    continue;
                }

                marker.Attach(result.value);

                // A brand new anchor can take a moment before the store accepts it.
                bool persisted = false;
                for (int attempt = 0; attempt < 20 && !persisted; attempt++)
                {
                    persisted = store.TryPersistAnchor(result.value.trackableId, marker.Id);
                    if (!persisted)
                    {
                        await Awaitable.WaitForSecondsAsync(0.25f, destroyCancellationToken);
                    }
                }

                marker.SetState(persisted ? MarkerState.Saved : MarkerState.NotSaved);
                saved += persisted ? 1 : 0;
            }

            log.Add($"Saved {saved} new anchor(s), {store.PersistedAnchorNames.Count} in total");
            LogDistances();
        });

        public void ExportAnchors() => Run("Export", async () =>
        {
            // A smaller export would replace the copy the room app reads, so it needs a second press.
            // The earlier backups are kept either way.
            int count = markers.Count(m => m.Anchor != null);
            int most = AnchorBackups.MostAnchors();
            if (count < most && Time.unscaledTime > confirmExportUntil)
            {
                confirmExportUntil = Time.unscaledTime + ConfirmSeconds;
                log.Add($"Only {count} anchor(s) here, an earlier backup holds {most}. " +
                        "Press Export again to confirm. The earlier backup is kept.");
                return;
            }
            confirmExportUntil = 0f;

            SaveRoomFiles();
            await WriteBackupAsync();
        });

        // Writes anchors-<time>-<count>.bin and makes anchors.bin a copy of it.
        private async Task<bool> WriteBackupAsync()
        {
            var batch = new XRAnchorTransferBatch();
            foreach (ProbeMarker marker in markers.Where(m => m.Anchor != null))
            {
                if (!batch.AddAnchor(marker.Anchor.trackableId, marker.Id))
                {
                    log.Add($"{marker.Id}: could not be added to the export");
                }
            }
            if (batch.AnchorNames.Count == 0)
            {
                log.Add("Nothing to export. Save an anchor first.");
                return false;
            }

            log.Add($"Exporting {batch.AnchorNames.Count} anchor(s)...");
            using (Stream data = await XRAnchorTransferBatch.ExportAsync(batch))
            {
                if (data == null)
                {
                    log.Add("Export FAILED");
                    return false;
                }

                string backup = AnchorBackups.NewPath(batch.AnchorNames.Count);
                data.Position = 0;
                using (FileStream file = new FileStream(backup, FileMode.CreateNew))
                {
                    data.CopyTo(file);
                }
                File.Copy(backup, AnchorBackups.LatestPath, true);
                log.Add($"Exported {Path.GetFileName(backup)}, {data.Length / 1024} KB");
            }
            return true;
        }

        public void ImportAnchors() => Run("Import", async () =>
        {
            // The backup with the most anchors, so that nothing is lost after a mistake.
            string source = AnchorBackups.Best(out _);
            if (source == null && File.Exists(AnchorBackups.LatestPath))
            {
                source = AnchorBackups.LatestPath;
            }
            if (source == null)
            {
                log.Add("No anchor backup in this app's LocalState folder");
                return;
            }

            log.Add($"Importing {Path.GetFileName(source)}...");
            XRAnchorTransferBatch batch;
            using (FileStream file = File.OpenRead(source))
            {
                batch = await XRAnchorTransferBatch.ImportAsync(file);
            }
            if (batch == null)
            {
                log.Add("Import FAILED");
                return;
            }

            log.Add($"File holds {batch.AnchorNames.Count} anchor(s)");
            foreach (string anchorName in batch.AnchorNames)
            {
                if (markers.Any(m => m.Id == anchorName))
                {
                    log.Add($"{anchorName}: already here, skipped");
                    continue;
                }

                TrackableId id = batch.LoadAnchor(anchorName);
                if (id == TrackableId.invalidId)
                {
                    log.Add($"{anchorName}: could not be loaded");
                    continue;
                }
                pending[id] = (anchorName, MarkerState.Imported);
            }
        });

        public void SaveMesh() => SaveRoomFiles();

        // The two files Unity reads, anchor positions and mesh, written together so that they
        // always use the same coordinates.
        private void SaveRoomFiles()
        {
            try
            {
                if (pending.Count > 0)
                {
                    log.Add("Anchors are still loading, try again in a moment");
                    return;
                }

                List<ProbeMarker> anchored = markers.Where(m => m.Anchor != null)
                    .OrderBy(m => Number(m.Id)).ThenBy(m => m.Id).ToList();

                // Keep the origin of the last export, so things already placed in Unity stay put.
                string previous = PreviousReference();
                ProbeMarker reference = anchored.FirstOrDefault(m => m.Id == previous) ?? anchored.FirstOrDefault();
                if (reference != null && !reference.IsTracked)
                {
                    log.Add($"Look at {reference.Id} until it shows, then try again");
                    return;
                }

                foreach (ProbeMarker marker in anchored.Where(m => !m.IsTracked))
                {
                    log.Add($"{marker.Id}: not located, left out of the room file");
                }
                if (markers.Any(m => m.Anchor == null))
                {
                    log.Add("Cubes that are not saved as anchors are left out");
                }

                var poses = anchored.Where(m => m.IsTracked)
                    .Select(m => (m.Id, new Pose(m.transform.position, m.transform.rotation)))
                    .ToList();
                string file = RoomExport.FilePrefix + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                var written = RoomExport.Write(Application.persistentDataPath, file,
                    reference != null ? reference.Id : null, poses, meshManager.meshes);
                log.Add($"Saved {file}: {poses.Count} anchor(s), {written.Triangles} triangles");
            }
            catch (Exception exception)
            {
                log.Add($"Save room failed: {exception.Message}");
                Debug.LogException(exception);
            }
        }

        private static string PreviousReference()
        {
            string last = Directory.GetFiles(Application.persistentDataPath, RoomExport.FilePrefix + "*.json")
                .OrderBy(path => path, StringComparer.Ordinal)
                .LastOrDefault();
            return last == null ? null : RoomExport.Load(last).referenceAnchor;
        }

        public void ToggleMesh()
        {
            meshShown = !meshShown;
            if (meshShown)
            {
                meshVisibility.Show();
            }
            else
            {
                meshVisibility.Hide();
            }
        }

        /// <summary>Pins the panel in place so it stays out of the way, or lets it follow again.</summary>
        public void TogglePanelFollow()
        {
            panelSolver.UpdateSolvers = !panelSolver.UpdateSolvers;
        }

        public void DeleteAll()
        {
            if (Time.unscaledTime > confirmDeleteUntil)
            {
                confirmDeleteUntil = Time.unscaledTime + ConfirmSeconds;
                log.Add("Press Delete all again to confirm. A backup of the anchors is made first.");
                if (markers.Any(m => m.Anchor != null))
                {
                    Run("Backup", () => WriteBackupAsync());
                }
                return;
            }

            if (busy)
            {
                log.Add("The backup is still being written, press Delete all again in a moment");
                return;
            }
            confirmDeleteUntil = 0f;

            foreach (ProbeMarker marker in markers)
            {
                ARAnchor anchor = marker.Anchor;
                Destroy(marker.gameObject);
                if (anchor != null)
                {
                    anchorManager.TryRemoveAnchor(anchor);
                }
            }
            markers.Clear();
            pending.Clear();
            store?.Clear();
            log.Add("All markers and saved anchors deleted");
        }

        private async void Run(string label, Func<Task> action)
        {
            if (store == null)
            {
                log.Add($"{label}: anchors are not available yet");
                return;
            }
            if (busy)
            {
                log.Add("Still working, wait a moment");
                return;
            }

            busy = true;
            try
            {
                await action();
            }
            catch (Exception exception)
            {
                log.Add($"{label} failed: {exception.Message}");
                Debug.LogException(exception);
            }
            finally
            {
                busy = false;
            }
        }

        // Distances between anchors do not depend on where the app started, so comparing these
        // log lines between sessions shows whether the anchors came back in the same arrangement.
        private void LogDistances()
        {
            List<ProbeMarker> anchored = markers.Where(m => m.Anchor != null).OrderBy(m => m.Id).ToList();
            if (anchored.Count < 2)
            {
                return;
            }

            var line = new StringBuilder("Distances (m):");
            for (int a = 0; a < anchored.Count; a++)
            {
                for (int b = a + 1; b < anchored.Count; b++)
                {
                    float distance = Vector3.Distance(anchored[a].transform.position, anchored[b].transform.position);
                    line.Append($" {anchored[a].Id}/{anchored[b].Id}={distance:F3}");
                }
            }
            log.Add(line.ToString());
        }

        private void RefreshStatus()
        {
            long triangles = 0;
            foreach (MeshFilter filter in meshManager.meshes)
            {
                if (filter != null && filter.sharedMesh != null && filter.sharedMesh.subMeshCount > 0)
                {
                    triangles += filter.sharedMesh.GetIndexCount(0) / 3;
                }
            }

            statusLabel.text =
                $"<b>{app}</b>\n" +
                $"Anchors: {markers.Count(m => m.IsTracked)} tracked of {markers.Count(m => m.Anchor != null)}, " +
                $"{store?.PersistedAnchorNames.Count ?? 0} saved, {pending.Count} loading\n" +
                $"Room mesh: {meshManager.meshes.Count} pieces, {triangles:N0} triangles\n\n" +
                log.Recent;
        }

        private static string DescribeApp()
        {
#if WINDOWS_UWP && !UNITY_EDITOR
            var id = Windows.ApplicationModel.Package.Current.Id;
            return $"{id.Name} {id.Version.Major}.{id.Version.Minor}.{id.Version.Build}";
#else
            return $"{Application.productName} (editor)";
#endif
        }
    }
}
