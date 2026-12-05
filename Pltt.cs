/*
 * Idmr.LfdReader.dll, Library file to read and write LFD resource files
 * Copyright (C) 2009-2026 Michael Gaisser (mjgaisser@gmail.com)
 * Licensed under the MPL v2.0 or later
 * 
 * Full notice in help/Idmr.LfdReader.chm
 * Version: 3.0+
 */

/* CHANGE LOG
 * [FIX] NumberOfColors was -1 instead of +1. Also changed to short so it can equal 256
 * v3.0, 260821
 * [UPD] Palette OBS'd in favor of a ConvertToPalette overload
 * [UPD] IndexRotator renamed to just Rotator
 * [UPD] RotateColors doesn't internally Clone anymore
 * [ADD] Dispose
 * v2.3, 230716
 * [NEW] IndexRotator
 * v1.2, 160712
 * [ADD] _isModified edits
 * v1.1, 141215
 * [UPD] changed license to MPL
 * v1.0
 */

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace Idmr.LfdReader
{
	/// <summary>Object for "PLTT" color palette resources</summary>
	/// <remarks>The Pltt resource is the definition of most colors used for LFD image formats. It uses 24-bit RGB to define the colors, up to 256 colors total.</remarks>
	/// <example><h4>Raw Data definition</h4>
	/// <code>
	/// RawData
	/// {
	///   /* 0x00 */ byte StartIndex;
	///   /* 0x01 */ byte EndIndex;
	///   /* 0x02 */ PlttColor[EndIndex - StartIndex + 1];
	///				 byte RotatorCount;
	///				 Rotator[RotatorCount]
	/// }
	/// 
	/// PlttColor
	/// {
	///   /* 0x00 */ byte Red;
	///   /* 0x01 */ byte Green;
	///   /* 0x02 */ byte Blue;
	/// }
	/// 
	/// Rotator
	/// {
	///   /* 0x00 */ short FrameDivider
	///   /* 0x02 */ byte StartIndex
	///   /* 0x03 */ byte EndIndex
	/// }
	/// </code>
	/// <para>The <see cref="StartIndex"/> defines the first ColorIndex that Color values are given for.
	/// The <see cref="EndIndex"/> likewise defines the last ColorIndex that is being defined.
	/// For example, the palette for the Battle Selection screen is defined in TOURDESK.LFD and begins at <i>StartIndex</i> = <b>0x20</b> and runs through <i>EndIndex</i> = <b>0xFF</b>.
	/// Within the program Pltts are loaded sequentially to create the working palette (hence <see cref="ConvertToPalette"/>).
	/// ColorIndexes in reality are called from the working palette, not from the individual Pltts.</para>
	/// <para>The Color values are simply RGB values ranging from <b>0x00-0xFF</b>.</para>
	/// <para>The typical values for the beginning range appear to be the standard 16 colors for <b>0x00-0x0F</b>, with greyscale values for <b>0x10-0x1F</b> as defined in EMPIRE.LFD:PLTTstandard.</para>
	/// <para>The <see cref="Rotator"/> is a rarely used functionality that cycles the defined color range at a given frequency.
	/// The <see cref="Rotator.FrameDivider"/> is such that (0x1333 / <i>FrameDivider</i> = n), where the cycle increments every "nth" frame.
	/// The indexes wrap around, so a starting range of {1 2 3} goes to {2 3 1}, {3 1 2}, then back to {1 2 3}.
	/// The Index values define the range. Right now the only known use is in CITY.LFD, it's visible as the blinking red aerial indicators and the yellow twinkling window lights.</para></example>

	public partial class Pltt : Resource
	{
		byte _startIndex = 0;
		byte _endIndex = 0;
		Color[] _entries = new Color[256];
		ColorIndexer _colorIndexer;
		readonly List<Rotator> _rotators = new List<Rotator>();
		RotatorIndexer _rotIndexer;

		#region constructors
		/// <summary>Blank constructor.</summary>
		/// <remarks>Defaults to a single color, set to <see cref="Color.Black"/>. Unused colors are initialized to <see cref="Color.Transparent"/>.</remarks>
		public Pltt()
		{
			_type = ResourceType.Pltt;
			_entries[0] = Color.Black;
			for (int i = 1; i < 256; i++) _entries[i] = Color.Transparent;
			_colorIndexer = new ColorIndexer(this);
			_rotIndexer = new RotatorIndexer(this);
		}
		/// <summary>Creates a new instance from an existing opened file.</summary>
		/// <param name="stream">The opened LFD file.</param>
		/// <param name="filePosition">The offset of the beginning of the resource.</param>
		/// <exception cref="Common.LoadFileException">Typically due to file corruption.</exception>
		public Pltt(FileStream stream, long filePosition) : this()
		{
			read(stream, filePosition);
		}
		/// <summary>Creates a new instance from an existing file.</summary>
		/// <param name="path">The full path to the unopened LFD file.</param>
		/// <param name="filePosition">The offset of the beginning of the resource.</param>
		/// <exception cref="Common.LoadFileException">Typically due to file corruption.</exception>
		public Pltt(string path, long filePosition) : this()
		{
			FileStream fsLFD = File.OpenRead(path);
			read(fsLFD, filePosition);
			fsLFD.Close();
		}
		#endregion constructors

		void read(FileStream stream, long filePosition)
		{
			try { _process(stream, filePosition); }
			catch (Exception x) { throw new Common.LoadFileException(x); }
		}

		/// <summary>Clean up any resources being used.</summary>
		/// <param name="disposing"><see langword="true"/> if managed resources should be disposed; otherwise, <see langword="false"/>.</param>
		protected override void Dispose(bool disposing)
		{
			if (_disposed) return;

			if (disposing)
			{
				_rotators.Clear();
			}
			_entries = null;
			_colorIndexer = null;
			_rotIndexer = null;
			base.Dispose(disposing);
		}
		#region public methods
		/// <summary>Processes raw data to populate the resource.</summary>
		/// <param name="raw">Raw byte data.</param>
		/// <param name="containsHeader">Whether or not <paramref name="raw"/> contains the resource Header information.</param>
		/// <exception cref="ArgumentException">Header-defined <see cref="Type"/> is not <see cref="Resource.ResourceType.Pltt"/>.</exception>
		/// <remarks>Unused entries are initialized to <see cref="Color.Transparent"/>.</remarks>
		public override void DecodeResource(byte[] raw, bool containsHeader)
		{
			_decodeResource(raw, containsHeader);
			if (_type != ResourceType.Pltt) throw new ArgumentException("Raw header is not for a Pltt resource");

			int offset = 0;
			_startIndex = _rawData[offset++];
			_endIndex = _rawData[offset++];
			for (int i = 0; i < _startIndex; i++) _entries[i] = Color.Transparent;
			for (int i = _startIndex; i <= _endIndex; i++, offset += 3) _entries[i] = Color.FromArgb(_rawData[offset], _rawData[offset + 1], _rawData[offset + 2]);
			for (int i = _endIndex + 1; i < 256; i++) _entries[i] = Color.Transparent;
			_rotators.Clear();
			RotatorCount = _rawData[offset++];
			if (RotatorCount == 0) return;

			for (int i = 0; i < RotatorCount; i++)
			{
				_rotators.Add(new Rotator
				{
					FrameDivider = BitConverter.ToInt16(_rawData, offset++),
					StartIndex = _rawData[++offset],
					EndIndex = _rawData[++offset]
				});
				_rotators[i].initializeColors(this);
				offset++;
			}
			_isModified = false;
		}

		/// <summary>Prepares the resource for writing and updates <see cref="Resource.RawData"/>.</summary>
		public override void EncodeResource()
		{
			byte[] raw = new byte[NumberOfColors * 3 + 3 + 4 * RotatorCount];
			raw[0] = _startIndex;
			raw[1] = _endIndex;
			int offset = 2;
			for (int i = _startIndex; i <= _endIndex; i++, offset += 3)
			{
				raw[offset] = _entries[i].R;
				raw[offset + 1] = _entries[i].G;
				raw[offset + 2] = _entries[i].B;
			}
			raw[offset++] = RotatorCount;
			for (int i = 0; i < RotatorCount; i++, offset += 4) Common.ArrayFunctions.WriteToArray(_rotators[i].getBytes(), raw, offset);
			_rawData = raw;
		}

		/// <summary>Generates a ColorPalette from multiple Pltt resources.</summary>
		/// <param name="resources">The resources used to create the palette.</param>
		/// <returns>A single ColorPalette to be applied to an image.</returns>
		/// <remarks>Unused colors are set to <see cref="Color.Transparent"/>.</remarks>
		public static ColorPalette ConvertToPalette(Pltt[] resources)
		{
			ColorPalette palette = new Bitmap(1, 1, PixelFormat.Format8bppIndexed).Palette;
			for (int i = 0; i < 256; i++) palette.Entries[i] = Color.Transparent;
			foreach (Pltt p in resources)
				for (int i = p.StartIndex; i <= p.EndIndex; i++)
					palette.Entries[i] = p.Entries[i];
			return palette;
		}
		/// <summary>Generates a ColorPalette of the resource.</summary>
		/// <returns>A ColorPalette to be applied to an image.</returns>
		/// <remarks>Unused colors are set to <see cref="Color.Transparent"/>.</remarks>
		public ColorPalette ConvertToPalette() => ConvertToPalette(new Pltt[] { this });
		#endregion public methods

		#region public properties
		/// <summary>Gets or sets the starting index of the color definitions.</summary>
		/// <remarks>If StartIndex is set to a lower value, new colors are initialized to <see cref="Color.Black"/>.
		/// If being set to a higher value, unused colors are re-initialized to <see cref="Color.Transparent"/>.</remarks>
		/// <exception cref="ArgumentOutOfRangeException">Value is greater than <see cref="EndIndex"/>.</exception>
		public byte StartIndex
		{
			get => _startIndex;
			set
			{
				if (value > _endIndex) throw new ArgumentOutOfRangeException("value", "value cannot be greater than EndIndex");
				if (value < _startIndex) for (int i = value; i < _startIndex; i++) _entries[i] = Color.Black;
				else for (int i = _startIndex; i < value; i++) _entries[i] = Color.Transparent;
				_startIndex = value;
				Dirty();
			}
		}
		/// <summary>Gets or sets the ending index of the color definitions.</summary>
		/// <remarks>If EndIndex is set to a higher value, new colors are initialized to <see cref="Color.Black"/>.
		/// If being set to a lower value, unused colors are re-initialized to <see cref="Color.Transparent"/>.</remarks>
		/// <exception cref="ArgumentOutOfRangeException">Value is less than <see cref="StartIndex"/>.</exception>
		public byte EndIndex
		{
			get => _endIndex;
			set
			{
				if (value < _startIndex) throw new ArgumentOutOfRangeException("value", "value cannot be less than StartIndex");
				if (value > _endIndex) for (int i = _endIndex + 1; i <= value; i++) _entries[i] = Color.Black;
				else for (int i = value + 1; i <= _endIndex; i++) _entries[i] = Color.Transparent;
				_endIndex = value;
				Dirty();
			}
		}
		/// <summary>Gets the total number of colors defined in the resource.</summary>
		public short NumberOfColors => (short)(_endIndex - _startIndex + 1);
		/// <summary>Gets the indexer for the colors.</summary>
		/// <remarks>Unused colors are <see cref="Color.Transparent"/>.</remarks>
		public ColorIndexer Entries => _colorIndexer;
		/// <summary>Gets the ColorPalette representation of the resource.</summary>
		/// <remarks>Indexes not used by the resource are <see cref="Color.Transparent"/>.</remarks>
		[Obsolete("Use ConvertToPalette()", true)]
		public ColorPalette Palette
		{
			get
			{
				ColorPalette pal = new Bitmap(1, 1, PixelFormat.Format8bppIndexed).Palette;
				for (int i = 0; i < _startIndex; i++) pal.Entries[i] = Color.Transparent;
				for (int i = _startIndex; i <= _endIndex; i++) pal.Entries[i] = _entries[i - _startIndex];
				for (int i = _endIndex + 1; i < 256; i++) pal.Entries[i] = Color.Transparent;
				return pal;
			}
		}

		/// <summary>Gets the number of <see cref="Rotator"/> entries defined in the resource.</summary>
		/// <remarks>This is almost always zero, but is used in CITY.LFD.</remarks>
		public byte RotatorCount { get; private set; }

		/// <summary>Gets the indexer for the rotators.</summary>
		public RotatorIndexer Rotators => _rotIndexer;
		#endregion public properties

		/// <summary>Defines a section of Colors that rotate through their indexes during view updates.</summary>
		/// <remarks>Used for blinking or twinkling effects. The color indexes wrap around as they advance, so it goes 1 2 3, 2 3 1, 3 1 2, 1 2 3.</remarks>
		public struct Rotator
		{
			/// <summary>Determine how often the colors are cycled.</summary>
			/// <remarks>Value is such that (0x1333 / FrameDivider = n), where every nth frame cycles.</remarks>
			public short FrameDivider { get; internal set; }
			/// <summary>Gets the starting index of the rotated colors.</summary>
			public byte StartIndex { get; internal set; }
			/// <summary>Gets the ending index of the rotated colors.</summary>
            public byte EndIndex { get; internal set; }

			internal byte[] getBytes()
			{
				byte[] bytes = new byte[4];
				Common.ArrayFunctions.WriteToArray(FrameDivider, bytes, 0);
				bytes[2] = StartIndex;
				bytes[3] = EndIndex;
				return bytes;
			}

			/// <summary>Gets the number of frames between cycle events.</summary>
			public short CycleFrequency => (short)(0x1333 / FrameDivider);

			/// <summary>Gets the range of affected colors.</summary>
			public Color[] RotatedColors { get; private set; }

			internal void initializeColors(Pltt pltt)
			{
                RotatedColors = new Color[EndIndex - StartIndex + 1];
                for (int c = 0; c < RotatedColors.Length; c++)
                    RotatedColors[c] = pltt.Entries[StartIndex + c];
            }

			/// <summary>Cycles the affected colors.</summary>
			public void RotateColors()
			{
				var old = RotatedColors[0];
				for (int c = 0; c < RotatedColors.Length - 1; c++)
					RotatedColors[c] = RotatedColors[c + 1];
				RotatedColors[RotatedColors.Length - 1] = old;
			}
        }
	}
}
