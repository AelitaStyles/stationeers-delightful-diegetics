// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Fabricators;

/// <summary>
/// Phosphor-terminal firmware-flash overlay mounted on a <see cref="FabricatorScreenView"/>
/// when an external mod writes custom firmware onto a printer.
/// </summary>
internal sealed class FabricatorFirmwareOverlay : MonoBehaviour {
	private const uint FlashBaseAddress = 0x08000000u;
	private const uint SectorSizeBytes = 0x1000u;
	private const int TotalSectors = 256;

	private static readonly Color BgColor = new(0.02f, 0.05f, 0.03f, 0.97f);
	private static readonly Color VerifiedBgColor = new(0.09f, 0.10f, 0.12f, 0.98f);
	private static readonly Color PhosphorGreen = new(0.28f, 0.96f, 0.48f, 1f);
	private static readonly Color WarnAmber = new(0.98f, 0.68f, 0.18f, 1f);
	private static readonly Color FaultRed = new(0.95f, 0.25f, 0.22f, 1f);
	private static readonly Color TrackColor = new(0.08f, 0.16f, 0.10f, 1f);

	private Image _bgImage;
	private RectTransform _contentGroup;
	private RectTransform _scanBar;
	private Image _scanBarImage;
	private TextMeshProUGUI _titleLabel;
	private TextMeshProUGUI _stageLabel;
	private TextMeshProUGUI _statusLabel;
	private RectTransform _barFill;
	private Image _barFillImage;

	private bool _active;
	private bool _verified;
	private float _elapsed;
	private float _duration;
	private float _nextTickTime;
	private uint _rng = 0x6D2B79F5u;
	private uint _finalCrc;
	private Action _onCompleted;

	/// <summary>Creates and attaches a dormant <see cref="FabricatorFirmwareOverlay"/> onto <paramref name="parent"/>.</summary>
	public static FabricatorFirmwareOverlay Attach(RectTransform parent) {
		GameObject go = new("FirmwareUploadOverlay", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		RectTransform rt = go.GetComponent<RectTransform>();
		rt.SetParent(parent, worldPositionStays: false);
		rt.anchorMin = Vector2.zero;
		rt.anchorMax = Vector2.one;
		rt.offsetMin = Vector2.zero;
		rt.offsetMax = Vector2.zero;

		go.GetComponent<LayoutElement>().ignoreLayout = true;
		Image bg = go.GetComponent<Image>();
		bg.color = BgColor;
		bg.raycastTarget = true;

		FabricatorFirmwareOverlay overlay = go.AddComponent<FabricatorFirmwareOverlay>();
		overlay._bgImage = bg;
		overlay.BuildVisuals(rt);
		go.SetActive(false);
		return overlay;
	}

	/// <summary>Starts the flash animation and invokes <paramref name="onCompleted"/> when finished.</summary>
	public void Play(float durationSeconds, string title, Action onCompleted, bool verified = false) {
		_duration = Mathf.Max(0.5f, durationSeconds);
		_elapsed = 0f;
		_nextTickTime = 0f;
		_finalCrc = NextUint();
		_onCompleted = onCompleted;
		_verified = verified;
		_active = true;

		ApplyTheme(title, verified);
		transform.SetAsLastSibling();
		gameObject.SetActive(true);
		UpdateFrameVisuals(0f);
	}

	private void ApplyTheme(string title, bool verified) {
		_bgImage.color = verified ? VerifiedBgColor : BgColor;
		_titleLabel.text = ResolveTitle(title, verified);
		_titleLabel.color = verified ? ScreenTheme.TextPrimary : PhosphorGreen;
		_statusLabel.color = verified ? ScreenTheme.TextMuted : new Color(0.24f, 0.76f, 0.40f, 0.9f);
		if (verified) {
			_contentGroup.anchoredPosition = Vector2.zero;
			_scanBarImage.color = Color.clear;
		}
	}

	private static string ResolveTitle(string title, bool verified) {
		if (!string.IsNullOrWhiteSpace(title)) {
			return title.Trim().ToUpperInvariant();
		}
		return verified ? "VERIFIED FIRMWARE" : "UNSIGNED FIRMWARE";
	}

	/// <summary>Cancels any active flash overlay without invoking the completion callback.</summary>
	public void Cancel() {
		_active = false;
		_onCompleted = null;
		if (gameObject.activeSelf) {
			gameObject.SetActive(false);
		}
	}

	private void Update() {
		if (!_active) {
			return;
		}
		_elapsed += Time.unscaledDeltaTime;
		float progress = Mathf.Clamp01(_elapsed / _duration);
		UpdateFrameVisuals(progress);

		if (progress >= 1f) {
			Action cb = _onCompleted;
			_active = false;
			_onCompleted = null;
			gameObject.SetActive(false);
			cb?.Invoke();
		}
	}

	private void BuildVisuals(RectTransform root) {
		GameObject content = new("Content", typeof(RectTransform));
		_contentGroup = content.GetComponent<RectTransform>();
		_contentGroup.SetParent(root, worldPositionStays: false);
		_contentGroup.anchorMin = new Vector2(0.06f, 0.08f);
		_contentGroup.anchorMax = new Vector2(0.94f, 0.92f);
		_contentGroup.offsetMin = Vector2.zero;
		_contentGroup.offsetMax = Vector2.zero;

		_titleLabel = CreateOverlayLabel(_contentGroup, "Title", new Vector2(0f, 0.78f), new Vector2(1f, 0.98f), 16f, PhosphorGreen, FontStyles.Bold);
		_stageLabel = CreateOverlayLabel(_contentGroup, "Stage", new Vector2(0f, 0.56f), new Vector2(1f, 0.76f), 12f, WarnAmber, FontStyles.Bold);
		_statusLabel = CreateOverlayLabel(_contentGroup, "Status", new Vector2(0f, 0.24f), new Vector2(1f, 0.54f), 10f, new Color(0.24f, 0.76f, 0.40f, 0.9f), FontStyles.Normal);

		BuildProgressBar(_contentGroup);
		BuildScanBar(root);
	}

	private void BuildProgressBar(RectTransform parent) {
		GameObject trackGo = new("ProgressTrack", typeof(RectTransform), typeof(Image));
		RectTransform trackRt = trackGo.GetComponent<RectTransform>();
		trackRt.SetParent(parent, worldPositionStays: false);
		trackRt.anchorMin = new Vector2(0f, 0.05f);
		trackRt.anchorMax = new Vector2(1f, 0.18f);
		trackRt.offsetMin = Vector2.zero;
		trackRt.offsetMax = Vector2.zero;
		trackGo.GetComponent<Image>().color = TrackColor;

		GameObject fillGo = new("ProgressFill", typeof(RectTransform), typeof(Image));
		_barFill = fillGo.GetComponent<RectTransform>();
		_barFill.SetParent(trackRt, worldPositionStays: false);
		_barFill.anchorMin = Vector2.zero;
		_barFill.anchorMax = new Vector2(0f, 1f);
		_barFill.offsetMin = Vector2.zero;
		_barFill.offsetMax = Vector2.zero;
		_barFillImage = fillGo.GetComponent<Image>();
		_barFillImage.color = PhosphorGreen;
	}

	private void BuildScanBar(RectTransform parent) {
		GameObject barGo = new("ScanBar", typeof(RectTransform), typeof(Image));
		_scanBar = barGo.GetComponent<RectTransform>();
		_scanBar.SetParent(parent, worldPositionStays: false);
		_scanBar.anchorMin = new Vector2(0f, 0.5f);
		_scanBar.anchorMax = new Vector2(1f, 0.54f);
		_scanBar.offsetMin = Vector2.zero;
		_scanBar.offsetMax = Vector2.zero;
		_scanBarImage = barGo.GetComponent<Image>();
		_scanBarImage.color = new Color(0.28f, 0.96f, 0.48f, 0.22f);
		_scanBarImage.raycastTarget = false;
	}

	private void UpdateFrameVisuals(float progress) {
		if (_barFill != null) {
			_barFill.anchorMax = new Vector2(progress, 1f);
		}

		if (_verified) {
			UpdateVerifiedVisuals(progress);
			return;
		}

		UpdateStageText(progress);
		if (Time.unscaledTime >= _nextTickTime) {
			_nextTickTime = Time.unscaledTime + 0.065f;
			TickBootloaderVisuals(progress);
		}
	}

	private void UpdateVerifiedVisuals(float progress) {
		int pct = Mathf.RoundToInt(progress * 100f);
		if (progress < 0.25f) {
			_stageLabel.text = $"VERIFYING SIGNATURE... {pct}%";
			_stageLabel.color = ScreenTheme.TextPrimary;
		} else if (progress < 0.85f) {
			_stageLabel.text = $"WRITING FLASH... {pct}%";
			_stageLabel.color = ScreenTheme.TextPrimary;
		} else {
			_stageLabel.text = "SIGNATURE VERIFIED";
			_stageLabel.color = UiTheme.TextSuccess;
		}
		_barFillImage.color = UiTheme.TextSuccess;
		if (_statusLabel != null) {
			int sector = Mathf.Clamp(Mathf.RoundToInt(progress * TotalSectors), 0, TotalSectors);
			_statusLabel.text = $"SIGNED IMAGE  SEC {sector:D3}/{TotalSectors}";
		}
	}

	private void UpdateStageText(float progress) {
		int pct = Mathf.RoundToInt(progress * 100f);
		if (progress < 0.30f) {
			_stageLabel.text = $"UNLOCKING FLASH... {pct}%";
			_stageLabel.color = (pct & 2) == 0 ? WarnAmber : FaultRed;
			_barFillImage.color = WarnAmber;
		} else if (progress < 0.84f) {
			_stageLabel.text = $"WRITING SECTORS... {pct}%";
			_stageLabel.color = PhosphorGreen;
			_barFillImage.color = PhosphorGreen;
		} else {
			_stageLabel.text = "CRC32 OK  REBOOTING";
			_stageLabel.color = PhosphorGreen;
			_barFillImage.color = PhosphorGreen;
		}
	}

	private void TickBootloaderVisuals(float progress) {
		bool isFlashing = progress < 0.84f;
		if (_contentGroup != null) {
			float jitterX = isFlashing ? ((NextRandom01() - 0.5f) * 6f) : 0f;
			_contentGroup.anchoredPosition = new Vector2(jitterX, 0f);
		}
		if (_scanBar != null && _scanBarImage != null) {
			float y = NextRandom01() * 0.92f;
			float h = 0.02f + (NextRandom01() * 0.06f);
			_scanBar.anchorMin = new Vector2(0f, y);
			_scanBar.anchorMax = new Vector2(1f, Mathf.Min(1f, y + h));
			_scanBarImage.color = isFlashing
				? new Color(0.28f, 0.96f, 0.48f, 0.12f + (NextRandom01() * 0.22f))
				: Color.clear;
		}
		if (_statusLabel != null) {
			_statusLabel.text = BuildBootloaderStatusLines(progress);
		}
	}

	private string BuildBootloaderStatusLines(float progress) {
		int sector = Mathf.Clamp(Mathf.RoundToInt(progress * TotalSectors), 0, TotalSectors);
		uint address = FlashBaseAddress + ((uint)sector * SectorSizeBytes);
		if (progress < 0.30f) {
			return $"WP_LOCK: CLR  SEC {sector:D3}/{TotalSectors}\nADDR 0x{address:X8}  ERASE";
		}
		if (progress < 0.84f) {
			return $"ADDR 0x{address:X8}  SEC {sector:D3}/{TotalSectors}\nWORD 0x{NextUint():X8}  WRITE";
		}
		uint endAddress = FlashBaseAddress + ((uint)TotalSectors * SectorSizeBytes);
		return $"ADDR 0x{endAddress:X8}  SEC {TotalSectors}/{TotalSectors}\nCRC32 0x{_finalCrc:X8}  OK";
	}

	private uint NextUint() {
		_rng ^= _rng << 13;
		_rng ^= _rng >> 17;
		_rng ^= _rng << 5;
		return _rng;
	}

	private float NextRandom01() => (NextUint() & 0xFFFFu) / 65535f;

	private static TextMeshProUGUI CreateOverlayLabel(
		RectTransform parent,
		string name,
		Vector2 anchorMin,
		Vector2 anchorMax,
		float fontSize,
		Color color,
		FontStyles style
	) {
		TextMeshProUGUI label = UiPrimitives.CreateLabel(parent, string.Empty, fontSize, color, style);
		label.name = name;
		label.alignment = TextAlignmentOptions.MidlineLeft;
		label.enableWordWrapping = true;
		label.raycastTarget = false;
		RectTransform rt = label.rectTransform;
		rt.anchorMin = anchorMin;
		rt.anchorMax = anchorMax;
		rt.offsetMin = Vector2.zero;
		rt.offsetMax = Vector2.zero;
		return label;
	}
}
