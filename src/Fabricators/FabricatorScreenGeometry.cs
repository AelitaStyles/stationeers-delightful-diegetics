// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Stationeers.ModKit;
using Stationeers.UiKit;
using UnityEngine;

namespace DelightfulDiegetics.Fabricators;

/// <summary>
/// Derives the flush WorldSpace mount pose and physical dimensions of a survival
/// <see cref="SimpleFabricatorBase"/> printer's built-in monitor, preferring an explicit
/// <c>DiegeticMonitor</c> quad when present and otherwise solving the tilted plane across
/// the Tier 2 touchscreen control colliders.
/// </summary>
internal static class FabricatorScreenGeometry {
	private const float MinWidthMeters = 0.22f;
	private const float MaxWidthMeters = 0.95f;
	private const float MinHeightMeters = 0.16f;
	private const float MaxHeightMeters = 0.75f;
	private const float CoplanarToleranceMeters = 0.14f;
	private const float MinTiltUpAlignment = 0.5f;
	private const float ScreenMarginMeters = 0.024f;
	private const float FrontClearanceMeters = 0.002f;

	/// <summary>
	/// Resolves the flush monitor mount pose in <paramref name="fabricator"/>'s local space
	/// for its current build state (Tier 1 or Tier 2).
	/// </summary>
	public static ScreenSurfacePose Resolve(SimpleFabricatorBase fabricator) {
		if (!ThingLifetime.IsAlive(fabricator) || fabricator.CurrentBuildStateIndex < 0 || !fabricator.IsStructureCompleted) {
			return default;
		}

		Transform root = fabricator.transform;

		// Prefer an explicit DiegeticMonitor marker quad on custom/remodelled MkI printer fascias.
		// Tier 1 stays activeInHierarchy on dual-tier printers when upgraded to Tier 2, so gate on TierOne.
		if (fabricator.CurrentTier == MachineTier.TierOne
			&& TryResolveExplicitMonitor(root, out ScreenSurfacePose explicitPose)) {
			return explicitPose;
		}

		// Use the active InfoPanel2 (Tier 2) or InfoPanel (Tier 1) to establish the monitor side,
		// then solve the exact tilted glass plane across all active touchscreen colliders.
		Collider panel = PickActivePanelCollider(fabricator);
		if (panel != null && TryResolvePanel(root, panel, out ScreenSurfacePose basePose)) {
			return ExpandAcrossTouchscreen(fabricator, root, panel, basePose);
		}

		// Secondary fallback: Tier 2 IconMaterial quad when present and active.
		if (fabricator.IconMaterial != null && fabricator.IconMaterial.gameObject.activeInHierarchy) {
			MeshFilter mf = fabricator.IconMaterial.GetComponent<MeshFilter>();
			if (mf != null && mf.sharedMesh != null
				&& DeviceScreenHost.TryResolveFromLocalBounds(
					root,
					fabricator.IconMaterial.transform,
					mf.sharedMesh.bounds,
					out ScreenSurfacePose iconPose,
					minWidthMeters: MinWidthMeters,
					maxWidthMeters: MaxWidthMeters,
					minHeightMeters: MinHeightMeters,
					maxHeightMeters: MaxHeightMeters
				)) {
				return ExpandAcrossTouchscreen(fabricator, root, null, iconPose);
			}
		}

		// Tertiary fallback: any inactive InfoPanel collider (e.g. during build-state transition).
		Collider fallbackPanel = fabricator.InfoPanel2 != null ? fabricator.InfoPanel2 : fabricator.InfoPanel;
		if (fallbackPanel != null && TryResolvePanel(root, fallbackPanel, out ScreenSurfacePose fallbackPose)) {
			return fallbackPose;
		}

		// Final fallback: front-centre face of the printer's overall bounds.
		return new ScreenSurfacePose(
			new Vector3(0f, 1.05f, 0.52f),
			Quaternion.LookRotation(Vector3.back, Vector3.up),
			0.42f,
			0.30f
		);
	}

	/// <summary>
	/// Solves the exact tilted monitor plane from the top-row (<c>Button1</c>, <c>Activate</c>,
	/// <c>Button2</c>) and bottom-row (<c>Button3</c>, <c>InfoPanel2</c>) touchscreen colliders
	/// so the canvas sits flush against angled Tier 2 glass without hovering.
	/// </summary>
	private static ScreenSurfacePose ExpandAcrossTouchscreen(
		SimpleFabricatorBase fabricator,
		Transform root,
		Collider activePanel,
		ScreenSurfacePose basePose
	) {
		Vector3 baseOrigin = basePose.LocalPosition;
		Vector3 right = basePose.LocalRotation * Vector3.right;
		Vector3 baseUp = basePose.LocalRotation * Vector3.up;
		Vector3 baseNormal = -(basePose.LocalRotation * Vector3.forward);

		List<Collider> topRow = new(4);
		List<Collider> botRow = new(4);
		List<Collider> allCandidates = new(8);
		CollectActiveTouchscreenColliders(fabricator, activePanel, topRow, botRow, allCandidates);

		// Estimate exact screen tilt from the vertical vs depth delta between top and bottom button rows.
		Vector3 up = baseUp;
		Vector3 normal = baseNormal;
		if (TryAverageCenter(root, baseOrigin, baseNormal, topRow, out Vector3 topCenter)
			&& TryAverageCenter(root, baseOrigin, baseNormal, botRow, out Vector3 botCenter)) {
			Vector3 rowDelta = topCenter - botCenter;
			Vector3 tiltedUp = Vector3.ProjectOnPlane(rowDelta, right);
			if (tiltedUp.sqrMagnitude > 0.0016f) {
				tiltedUp.Normalize();
				if (Vector3.Dot(tiltedUp, baseUp) < 0f) {
					tiltedUp = -tiltedUp;
				}
				if (Vector3.Dot(tiltedUp, baseUp) >= MinTiltUpAlignment) {
					Vector3 tiltedNormal = Vector3.Cross(tiltedUp, right);
					if (tiltedNormal.sqrMagnitude > 0.0001f) {
						tiltedNormal.Normalize();
						if (Vector3.Dot(tiltedNormal, baseNormal) < 0f) {
							tiltedNormal = -tiltedNormal;
						}
						up = tiltedUp;
						normal = tiltedNormal;
					}
				}
			}
		}

		Quaternion screenRot = Quaternion.LookRotation(-normal, up);

		float minX = float.PositiveInfinity;
		float maxX = float.NegativeInfinity;
		float minY = float.PositiveInfinity;
		float maxY = float.NegativeInfinity;
		float sumCenterZ = 0f;
		int matched = 0;

		for (int i = 0; i < allCandidates.Count; i++) {
			Collider col = allCandidates[i];
			if (col == null || !col.gameObject.activeInHierarchy) continue;
			if (!TryGetColliderLocalBounds(col, out Bounds localBounds)) continue;

			Vector3 localCenter = root.InverseTransformPoint(col.transform.TransformPoint(localBounds.center));
			float planeDist = Vector3.Dot(localCenter - baseOrigin, normal);
			if (Mathf.Abs(planeDist) > CoplanarToleranceMeters) continue;

			sumCenterZ += planeDist;

			Vector3 c = localBounds.center;
			Vector3 e = localBounds.extents;
			for (int sx = -1; sx <= 1; sx += 2) {
				for (int sy = -1; sy <= 1; sy += 2) {
					for (int sz = -1; sz <= 1; sz += 2) {
						Vector3 cornerLocal = new(c.x + sx * e.x, c.y + sy * e.y, c.z + sz * e.z);
						Vector3 cornerRoot = root.InverseTransformPoint(col.transform.TransformPoint(cornerLocal));
						Vector3 rel = cornerRoot - baseOrigin;

						float px = Vector3.Dot(rel, right);
						float py = Vector3.Dot(rel, up);

						if (px < minX) minX = px;
						if (px > maxX) maxX = px;
						if (py < minY) minY = py;
						if (py > maxY) maxY = py;
					}
				}
			}
			matched++;
		}

		if (matched < 2) {
			return basePose;
		}

		// Seat the canvas right on the collider mid-plane (+2 mm) so it lies flush on the recessed glass.
		float avgZ = sumCenterZ / matched;
		float width = Mathf.Clamp((maxX - minX) + ScreenMarginMeters * 2f, MinWidthMeters, MaxWidthMeters);
		float height = Mathf.Clamp((maxY - minY) + ScreenMarginMeters * 2f, MinHeightMeters, MaxHeightMeters);
		Vector3 centerOffset = right * ((minX + maxX) * 0.5f)
			+ up * ((minY + maxY) * 0.5f)
			+ normal * (avgZ + FrontClearanceMeters);

		return new ScreenSurfacePose(baseOrigin + centerOffset, screenRot, width, height);
	}

	/// <summary>
	/// Collects touchscreen button and info-panel colliders belonging strictly to
	/// <paramref name="fabricator"/>'s current build tier. Dual-tier printers leave <c>Tier1/State4</c>
	/// active in the hierarchy when upgraded to Tier 2, so colliders from the opposite tier are excluded.
	/// </summary>
	private static void CollectActiveTouchscreenColliders(
		SimpleFabricatorBase fabricator,
		Collider activePanel,
		List<Collider> topRow,
		List<Collider> botRow,
		List<Collider> allCandidates
	) {
		MachineTier tier = fabricator.CurrentTier;
		AddActivePanel(activePanel, tier, botRow, allCandidates);

		List<Interactable> currentInteractables = fabricator.CurrentBuildState?.Interactables;
		if (currentInteractables != null && currentInteractables.Count > 0) {
			CollectFromInteractables(currentInteractables, tier, topRow, botRow, allCandidates);
		} else {
			CollectFromInteractables(fabricator.Interactables, tier, topRow, botRow, allCandidates);
		}

		AddActivePanel(fabricator.InteractButton1?.Collider, tier, topRow, allCandidates);
		AddActivePanel(fabricator.InteractActivate?.Collider, tier, topRow, allCandidates);
		AddActivePanel(fabricator.InteractButton2?.Collider, tier, topRow, allCandidates);
		AddActivePanel(fabricator.InteractButton3?.Collider, tier, botRow, allCandidates);
	}

	/// <summary>
	/// Categorises active touchscreen button colliders from <paramref name="interactables"/> into top and bottom rows.
	/// </summary>
	private static void CollectFromInteractables(
		List<Interactable> interactables,
		MachineTier tier,
		List<Collider> topRow,
		List<Collider> botRow,
		List<Collider> allCandidates
	) {
		if (interactables == null) return;
		for (int i = 0; i < interactables.Count; i++) {
			Interactable inter = interactables[i];
			if (inter == null || inter.Collider == null) continue;
			switch (inter.Action) {
				case InteractableType.Button1:
				case InteractableType.Button2:
				case InteractableType.Activate:
					AddActivePanel(inter.Collider, tier, topRow, allCandidates);
					break;
				case InteractableType.Button3:
					AddActivePanel(inter.Collider, tier, botRow, allCandidates);
					break;
			}
		}
	}

	/// <summary>
	/// Adds <paramref name="col"/> to <paramref name="row"/> and <paramref name="allCandidates"/>
	/// if it is active in the hierarchy, belongs to <paramref name="tier"/>, and is not already recorded.
	/// </summary>
	private static void AddActivePanel(Collider col, MachineTier tier, List<Collider> row, List<Collider> allCandidates) {
		if (col == null || !col.gameObject.activeInHierarchy || !IsColliderOnTier(col.transform, tier)) return;
		if (!row.Contains(col)) {
			row.Add(col);
		}
		if (!allCandidates.Contains(col)) {
			allCandidates.Add(col);
		}
	}

	/// <summary>
	/// Returns <c>false</c> when <paramref name="tf"/> sits under the opposite tier's root (<c>Tier1</c> vs <c>Tier2</c>).
	/// </summary>
	private static bool IsColliderOnTier(Transform tf, MachineTier tier) {
		string forbiddenAncestor = tier == MachineTier.TierTwo ? "Tier1" : "Tier2";
		for (Transform cur = tf; cur != null; cur = cur.parent) {
			if (cur.name == forbiddenAncestor) {
				return false;
			}
		}
		return true;
	}

	/// <summary>
	/// Computes the average root-local centre of all active, roughly coplanar colliders in <paramref name="group"/>.
	/// </summary>
	private static bool TryAverageCenter(
		Transform root,
		Vector3 baseOrigin,
		Vector3 baseNormal,
		List<Collider> group,
		out Vector3 average
	) {
		Vector3 sum = Vector3.zero;
		int count = 0;
		for (int i = 0; i < group.Count; i++) {
			Collider col = group[i];
			if (col == null || !col.gameObject.activeInHierarchy) continue;
			if (!TryGetColliderLocalBounds(col, out Bounds localBounds)) continue;

			Vector3 localCenter = root.InverseTransformPoint(col.transform.TransformPoint(localBounds.center));
			if (Mathf.Abs(Vector3.Dot(localCenter - baseOrigin, baseNormal)) > CoplanarToleranceMeters) continue;

			sum += localCenter;
			count++;
		}

		if (count == 0) {
			average = Vector3.zero;
			return false;
		}
		average = sum / count;
		return true;
	}

	/// <summary>
	/// Extracts local-space bounds from a <see cref="BoxCollider"/> or <see cref="MeshCollider"/>.
	/// </summary>
	private static bool TryGetColliderLocalBounds(Collider collider, out Bounds bounds) {
		if (collider is BoxCollider box) {
			bounds = new Bounds(box.center, box.size);
			return true;
		}
		if (collider is MeshCollider meshCol && meshCol.sharedMesh != null) {
			bounds = meshCol.sharedMesh.bounds;
			return true;
		}
		bounds = default;
		return false;
	}

	/// <summary>
	/// Locates an active child mesh named <c>DiegeticMonitor</c> (exported from Blender) and
	/// resolves a pixel-exact flush pose from its mesh bounds.
	/// </summary>
	private static bool TryResolveExplicitMonitor(Transform root, out ScreenSurfacePose pose) {
		Transform[] children = root.GetComponentsInChildren<Transform>(includeInactive: false);
		for (int i = 0; i < children.Length; i++) {
			Transform child = children[i];
			if (child == null || child.name != FabricatorMeshOverrides.MonitorChildName) continue;
			if (!child.TryGetComponent(out MeshFilter mf) || mf.sharedMesh == null) continue;

			if (DeviceScreenHost.TryResolveFromLocalBounds(
				root,
				child,
				mf.sharedMesh.bounds,
				out pose,
				insetScale: 0.98f,
				surfaceOffsetMeters: 0.003f,
				minWidthMeters: MinWidthMeters,
				maxWidthMeters: MaxWidthMeters,
				minHeightMeters: MinHeightMeters,
				maxHeightMeters: MaxHeightMeters
			)) {
				return true;
			}
		}

		pose = default;
		return false;
	}

	/// <summary>
	/// Selects the monitor info-panel collider matching <paramref name="fabricator"/>'s active build tier.
	/// </summary>
	private static Collider PickActivePanelCollider(SimpleFabricatorBase fabricator) {
		MachineTier tier = fabricator.CurrentTier;
		if (tier == MachineTier.TierTwo) {
			if (fabricator.InfoPanel2 != null && fabricator.InfoPanel2.gameObject.activeInHierarchy && IsColliderOnTier(fabricator.InfoPanel2.transform, tier)) {
				return fabricator.InfoPanel2;
			}
			Transform tier2Info = fabricator.transform.Find("Tier2/Structure/BoxColliderTriggerInfo");
			if (tier2Info != null && tier2Info.gameObject.activeInHierarchy && tier2Info.TryGetComponent(out Collider tier2Col)) {
				return tier2Col;
			}
		}
		if (fabricator.InfoPanel != null && fabricator.InfoPanel.gameObject.activeInHierarchy && IsColliderOnTier(fabricator.InfoPanel.transform, tier)) {
			return fabricator.InfoPanel;
		}
		return null;
	}

	/// <summary>
	/// Resolves a monitor collider via <see cref="DeviceScreenHost"/> using printer dimension bounds.
	/// </summary>
	private static bool TryResolvePanel(Transform root, Collider collider, out ScreenSurfacePose pose) {
		return DeviceScreenHost.TryResolveFromCollider(
			root,
			collider,
			out pose,
			minWidthMeters: MinWidthMeters,
			maxWidthMeters: MaxWidthMeters,
			minHeightMeters: MinHeightMeters,
			maxHeightMeters: MaxHeightMeters
		);
	}
}
