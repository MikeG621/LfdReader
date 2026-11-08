/*
 * Idmr.LfdReader.dll, Library file to read and write LFD resource files
 * Copyright (C) 2009-2026 Michael Gaisser (mjgaisser@gmail.com)
 * Licensed under the MPL v2.0 or later
 * 
 * Full notice in help/Idmr.LfdReader.chm
 * Version: 3.1
 */

/* CHANGE LOG
 * v3.1, 261107
 * [UPD] Mostly just the example XML for now, minor fixes due to CRFT updates
 * v3.0, 260821
 * [UPD] Indexers replaced with ReadOnlyCollection
 * v2.1, 221030
 * [UPD] Properties now have internal sets
 * [NEW] Creation of Lines during Decode
 * v2.0, 210309
 * [NEW] Created
 */

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using Idmr.Common;

namespace Idmr.LfdReader
{
	/// <summary>Object for "SHIP" mesh resources.</summary>
	/// <remarks>This is the third iteration of craft mesh data, used in TIE. This format adds designations to mesh data such as MainHull or Engine, and is the precursor to the OPT format.<br/>
	/// Resource is read-only.</remarks>
	/// <seealso cref="Cplx"/>
	/// <seealso cref="Crft"/>
	/// <example>
	/// <h4>Raw Data definition</h4>
	/// <code>
	/// RawData
	/// {
	///   /* 0x00 */ short JumpToNext
	///   /* 0x02 */ byte[30] Unknown
	///   /* 0x20 */ byte NumComponents
	///   /* 0x21 */ byte NumShadingSets
	///   /* 0x22 */ short Unknown
	///   /* 0x24 */ ShadingHeader[NumShadingSets]
	/// 			 MeshSettings[NumComponents]
	/// 			 Component[NumComponents]
	/// }
	/// 
	/// ShadingHeader (size 0x6)
	/// {
	///   /* 0x00 */ short Offset
	///   /* 0x02 */ int Distance
	/// }
	/// 
	/// MeshSettings (size 0x40)
	/// {
	///   /* 0x00 */ short Type (enum)
	///   /* 0x2B */ byte NumHardpoints
	///   /* 0x2C */ short ComponentOffset
	///   /* 0x2E */ short HardpointOffset
	///	}
	///	
	/// Component
	/// {
	///   /* 0x00 */ LodHeader[]
	/// 			 LodMesh[]
	/// }
	/// 
	/// LodHeader (size 0x6)
	/// {
	///   /* 0x00 */ int Distance
	///   /* 0x04 */ short Offset
	/// }
	/// 
	/// LodMesh
	/// {
	///   /* 0x00 */ byte Signature
	///   /* 0x01 */ byte Unknown
	///   /* 0x02 */ byte NumVertices
	///   /* 0x03 */ byte Unknown
	///   /* 0x04 */ byte NumShapes
	///   /* 0x05 */ byte[NumShapes] ColorIndices
	/// 			 Vertex16 MinimumBound
	/// 			 Vertex16 MaximumBound
	/// 			 Vertex16[NumVertices] MeshVertices
	/// 			 Vertex16[NumVertices] VertexNormals
	/// 			 ShapeHeader[NumShapes]
	/// 			 Shape[NumShapes]    MeshGeometry
	/// 			 Unknown1[NumShapes]
	/// 			 short NumMarkShapes
	/// 			 MarkHeader[NumMarkShapes]
	/// 			 MarkShape[NumMarkShapes]
	/// }
	/// 
	/// Vertex16 (size 0x6)
	/// {
	///   /* 0x00 */ short X
	///   /* 0x02 */ short Y
	///   /* 0x04 */ short Z
	/// }
	/// 
	/// ShapeHeader (size 0x8)
	/// {
	///   /* 0x00 */ Vertex16 FaceNormal
	///   /* 0x06 */ short Offset
	/// }
	/// 
	/// Shape
	/// {
	///   /* 0x00 */ byte Type
	///   /* 0x01 */ byte[] Data
	/// }
	/// 
	/// Unknown1 (size 0x3)
	/// {
	///   /* 0x00 */ byte
	///   /* 0x01 */ short
	/// }
	/// 
	/// MarkHeader (size 0x3)
	/// {
	///   /* 0x00 */ byte ID
	///   /* 0x01 */ short Offset
	/// }
	/// 
	/// MarkShape
	/// {
	///   /* 0x00 */ byte MarkCount
	///   /* 0x01 */ byte[MarkCount] Colors
	///              MarkInfo[MarkCount]
	/// }
	/// 
	/// MarkInfo
	/// {
	///   /* 0x00 */ byte Type
	///   #if (Type == 1)
	///     /* 0x01 */ byte VertexCount
	///     /* 0x02 */ VertexInfo[VertexCount]
	///   #elseif (Type == 2 || (Type &gt;= 0x11 &amp;&amp; Type &lt;= 0xFE)) // Line type of increasing thickness
	///     /* 0x01 */ VertexInfo[2]
	///   #elseif (Type == 0xFF)
	///     /* 0x01 */ int ClippingDistance
	///   #else // Poly
	///     /* 0x01 */ VertexInfo[Type]
	///   #endif
	///	}
	/// 
	/// VertexInfo
	/// {
	///   /* 0x00 */ byte VertexID
	///   /* 0x01 */ byte LeftFactor
	///   /* 0x02 */ byte RightFactor
	/// }
	/// </code>
	/// <para>The first <i>JumpToNext</i> value is the remaining data after it, so it will always equal (<see cref="Resource.Length"/>-2). Allows skipping over the resource during I/O.</para>
	/// <para>The <i>ComponentsOffsets</i> values are jump offsets from the beginning of their respective MeshSettings, such that if an offset value is at location (p+0x2C), the component will be at (p+offset).</para>
	/// <para>The <i>LodHeader.Offset</i> is a jump offset from the beginning of the LodHeader object, such that if LodHeader[i] is at location p, the Mesh will start at (p+offset).
	/// This also means that LodHeader[0].Offset will be the entire length of the array.
	/// There isn't a defined length for the LOD arrays, rather the last LOD will have a <see cref="Crft.Lod.Distance">Distance</see> of <b>0x7FFFFFFF</b>.</para>
	/// <para>In <i>LodMesh.MeshVertices</i>, if the top byte of a value is <b>0x7F</b> then it's repeating a previous vertex's value.
	/// The repeat will match the sub-type (X-X, Y-Y, Z-Z) and the appropriate index is calculated with the bottom byte, right-shifted once, and subtracted from the current index.
	/// E.g. if the current index is 5 and the Y value is 0x7F02, then it will be using MeshVertices[5 - (2 &gt;&gt; 1)].Y, or [4].Y.</para>
	/// <para><i>ShapeHeader.Offset</i> is a jump offset from the beginning of the ShapeHeader object, similar to LodHeader.Offset.</para>
	/// <para><see cref="Crft.Lod.Shape.Type">Shape.Type</see> uses the bottom nibble for the number of vertices, top nibble for type as a bitfield. The first bit is IsTwoSided, the second bit is IsGouraudShaded.
	/// <see cref="Crft.Lod.Shape.Data">Data</see> is length(3 + (numVertices* 2)).
	/// If the number of vertices is 2, then Data has a pair of vertex indexes for a line defined in Data[2] and Data[3]. Data[0] is the radius of the line.
	/// Otherwise, for each vertex there is a line, with the vertex indexes defined in Data[v * 2] and Data[(v + 1) * 2].</para>
	/// <para>After that there's some Unknown data which is currently not read into the class. Then we reach the markings for FlightGroup colors.
	/// The Offset within MarkHeader points to the MarkShape struct, measured from the MarkHeader start position.<br/>
	/// Colors should be mapped to VGA.PAC, according to the documentation I've seen.<br/>
	/// Some meshes are missing the <i>Unknown1</i> array. I've noticed this in SPECIES.LFD:SHIPCONTAIN, on a <i>Signature</i>=81 LOD.</para></example>
	public partial class Ship : Resource
	{
		/// <summary>Defines the functionality of the mesh in-game.</summary>
		public enum MeshType : short
		{
			/// <summary>General mesh</summary>
			Default,
			/// <summary>Main body, no special behavior</summary>
			MainHull,
			/// <summary>Wing component, no special behavior</summary>
			Wing,
			/// <summary>Main body, no special behavior</summary>
			Fuselage,
			/// <summary>Destructable static gun emplacement</summary>
			GunTurret,
			/// <summary>Destructable static gun emplacement</summary>
			SmallGun,
			/// <summary>Engines</summary>
			Engine,
			/// <summary>Bridge, no special behavior</summary>
			Bridge,
			/// <summary>Shield Generator</summary>
			ShieldGen,
			/// <summary>Power systems, no special behavior</summary>
			EnergyGen,
			/// <summary>Destrucable warhead launcher</summary>
			Launcher,
			/// <summary>Destrucable communication system</summary>
			CommSys,
			/// <summary>Beam emitter</summary>
			BeamSys,
			/// <summary>Beam emitter</summary>
			CommandVBeam,
			/// <summary>External docking platform</summary>
			DockingPlat,
			/// <summary>External landing platform</summary>
			LandingPlat,
			/// <summary>Internal hangar</summary>
			Hangar,
			/// <summary>Cargo component</summary>
			CargoPod,
			/// <summary>Main body, no special behavior</summary>
			MiscHull,
			/// <summary>Antenna</summary>
			Antenna,
			/// <summary>Rotating wing, S-foils</summary>
			RotWing,
			/// <summary>Rotating destructable gun emplacement</summary>
			RotGunTurret,
			/// <summary>Rotating destructable warhead launcher</summary>
			RotLauncher,
			/// <summary>Rotating destructable communications system</summary>
			RotCommSys,
			/// <summary>Rotating beam emitter</summary>
			RotBeamSys,
			/// <summary>Rotating beam emitter</summary>
			RotCommandBeam,
			/// <summary>Unused</summary>
			/// <remarks>Hatch</remarks>
			Custom1,
			/// <summary>Unused</summary>
			/// <remarks>Custom</remarks>
			Custom2,
			/// <summary>Unused</summary>
			/// <remarks>WeapSys1</remarks>
			Custom3,
			/// <summary>Unused</summary>
			/// <remarks>WeapSys2</remarks>
			Custom4,
			/// <summary>Unused</summary>
			/// <remarks>PowerReg</remarks>
			Custom5,
			/// <summary>Unused</summary>
			/// <remarks>Reactor</remarks>
			Custom6
		}

		#region constructors
		/// <summary>Blank constructor.</summary>
		public Ship()
		{
			_type = ResourceType.Ship;
		}
		/// <summary>Creates a new instance from an existing opened file.</summary>
		/// <param name="stream">The opened LFD file.</param>
		/// <param name="filePosition">The offset of the beginning of the resource.</param>
		/// <exception cref="LoadFileException">Typically due to file corruption.</exception>
		public Ship(FileStream stream, long filePosition)
		{
			read(stream, filePosition);
		}
		/// <summary>Creates a new instance from an existing file.</summary>
		/// <param name="path">The full path to the unopened LFD file.</param>
		/// <param name="filePosition">The offset of the beginning of the resource.</param>
		/// <exception cref="LoadFileException">Typically due to file corruption.</exception>
		public Ship(string path, long filePosition)
		{
			FileStream stream = File.OpenRead(path);
			read(stream, filePosition);
			stream.Close();
		}
		#endregion

		void read(FileStream stream, long filePosition)
		{
			try
			{
				_process(stream, filePosition);
			}
			catch (Exception x) { throw new LoadFileException(x); }
		}

		/// <summary>Clean up any resources being used.</summary>
		/// <param name="disposing"><see langword="true"/> if managed resources should be disposed; otherwise, <see langword="false"/>.</param>
		protected override void Dispose(bool disposing)
		{
			if (_disposed) return;

			if (disposing) { /* do nothing */ }
			foreach (var c in Components)
			{
				foreach (var lod in c.Lods)
				{
					lod.MeshVertices = null;
					lod.VertexNormals = null;
					foreach (var s in lod.Shapes)
					{
						s.Data = null;
						s.Lines = null;
					}
					lod.Shapes = null;
				}
				c.Lods = null;
			}
			Components = null;
			ShadingSets = null;
			Unknowns = null;
			base.Dispose(disposing);
		}

		/// <summary>Processes raw data to populate the resource.</summary>
		/// <param name="raw">Raw byte data.</param>
		/// <param name="containsHeader">Whether or not <paramref name="raw"/> contains the resource Header information.</param>
		/// <exception cref="ArgumentException">Header-defined <see cref="Type"/> from the LFD is not <see cref="Resource.ResourceType.Ship"/>.</exception>
		public override void DecodeResource(byte[] raw, bool containsHeader)
		{
			_decodeResource(raw, containsHeader);
			if (_type != ResourceType.Ship) throw new ArgumentException("Raw header is not for a Ship resource");

			int pos = 2;
			byte[] unks = new byte[30];
			ArrayFunctions.TrimArray(_rawData, pos, unks);
			pos += unks.Length;
			Unknowns = Array.AsReadOnly(unks);
			byte componentCount = _rawData[pos++];
			Component[] components = new Component[componentCount];
			byte shadingCount = _rawData[pos++];
			Unknown = BitConverter.ToInt16(_rawData, pos);
			pos += 2;
			if (shadingCount != 0)
			{
				ReadOnlyCollection<byte>[] sets = new ReadOnlyCollection<byte>[shadingCount];
				int setLength = 6;
				for (int i = 0; i < shadingCount; i++)
				{
					byte[] shadingSet = new byte[setLength];
					ArrayFunctions.TrimArray(_rawData, pos, shadingSet);
					pos += setLength;
					sets[i] = Array.AsReadOnly(shadingSet);
				}
				ShadingSets = Array.AsReadOnly(sets);
			}
			else ShadingSets = null;

			int componentJumpStart = pos;
			short[] meshTypes = new short[componentCount];
			short[] componentJumps = new short[componentCount];
			for (int i = 0; i < componentCount; i++)
			{
				meshTypes[i] = BitConverter.ToInt16(_rawData, pos);
				componentJumps[i] = BitConverter.ToInt16(_rawData, pos + 0x2C);
				pos += 0x40;
			}
			for (int c = 0; c < componentCount; c++)
			{
				pos = componentJumpStart + c * 0x40 + componentJumps[c];
				List<int> lodDistances = new List<int>();
				List<short> lodJumps = new List<short>();
				int lodCount = 0;
				do
				{
					lodDistances.Add(BitConverter.ToInt32(_rawData, pos + lodCount * 6));
					lodJumps.Add(BitConverter.ToInt16(_rawData, pos + 4 + lodCount * 6));
					lodCount++;
				}
				while (lodDistances[lodDistances.Count - 1] != int.MaxValue);

				components[c] = new Component(lodCount) { MeshType = (MeshType)meshTypes[c] };
				for (int l = 0; l < lodCount; l++)
				{
					Cplx.Lod lod = components[c].Lods[l];
					lod.Distance = lodDistances[l];
					pos = componentJumpStart + c * 0x40 + componentJumps[c] + l * 6 + lodJumps[l];

					pos++; //skip Signature
					lod.Unknown1 = _rawData[pos++];
					byte vertexCount = _rawData[pos++];
					lod.Unknown2 = _rawData[pos++];
					byte shapeCount = _rawData[pos++];
					byte[] colors = new byte[shapeCount];
					ArrayFunctions.TrimArray(_rawData, pos, colors);
					pos += shapeCount;

					lod.MinimumBound = new Crft.Lod.Vertex16(_rawData, ref pos);
					lod.MaximumBound = new Crft.Lod.Vertex16(_rawData, ref pos);

					Crft.Lod.Vertex16[] vertices = new Crft.Lod.Vertex16[vertexCount];
					for (int v = 0; v < vertexCount; v++)
					{
						vertices[v] = new Crft.Lod.Vertex16(_rawData, ref pos);

						for (int i = 0; i < 3; i++)
						{
							if ((vertices[v][i] & 0xFF00) == 0x7F00)
							{
								int delta = (vertices[v][i] & 0x00FF) >> 1;
								vertices[v][i] = vertices[v - delta][i];
							}
						}
					}
					lod.MeshVertices = Array.AsReadOnly(vertices);
					Crft.Lod.Vector16[] normals = new Crft.Lod.Vector16[vertexCount];
					for (int v = 0; v < vertexCount; v++)
					{
						normals[v] = new Crft.Lod.Vector16(_rawData, ref pos);
					}
					lod.VertexNormals = Array.AsReadOnly(normals);

					normals = new Crft.Lod.Vector16[shapeCount];
					short[] shapeJumps = new short[shapeCount];
					int shapeJumpStart = pos;
					for (int s = 0; s < shapeCount; s++)
					{
						normals[s] = new Crft.Lod.Vector16(_rawData, ref pos);
						shapeJumps[s] = BitConverter.ToInt16(_rawData, pos);
						pos += 2;
					}
					Crft.Lod.Shape[] shapes = new Crft.Lod.Shape[shapeCount];
					for (int s = 0; s < shapeCount; s++)
					{
						shapes[s] = new Crft.Lod.Shape();
						pos = shapeJumpStart + s * 8 + shapeJumps[s];
						shapes[s].Color = colors[s];
						shapes[s].FaceNormal = normals[s];
						shapes[s].Type = _rawData[pos++];
						int len = (shapes[s].Type & 0x0F) * 2 + 3;
						byte[] data = new byte[len];
						ArrayFunctions.TrimArray(_rawData, pos, data);
						pos += len;
						shapes[s].Data = Array.AsReadOnly(data);

                        byte shapeVertexCount = (byte)(shapes[s].Type & 0xF);
                        Crft.Lod.Line[] lines = new Crft.Lod.Line[shapeVertexCount / 2];
                        if (shapeVertexCount == 2)
                            lines[0] = new Crft.Lod.Line(shapes[s].Data[2], shapes[s].Data[3]);
                        else
                            for (int ln = 0; ln < lines.Length; ln++)
                                lines[ln] = new Crft.Lod.Line(shapes[s].Data[ln * 2], shapes[s].Data[(ln + 1) * 2]);
                        shapes[s].Lines = Array.AsReadOnly(lines);
                    }
					//short unkCount;
					try
					{
						for (int s = 0; s < shapeCount; s++)
						{
							shapes[s].Unknown1 = _rawData[pos++];
							shapes[s].Unknown2 = BitConverter.ToInt16(_rawData, pos);   // this throws in SHIPCONTAIN, effectively these values are missing
							pos += 2;
						}
						//unkCount = BitConverter.ToInt16(_rawData, pos);
					}
					catch
					{
						//unkCount = 0;
					}	// if it threw, assume it doesn't exist and skip the Unks since now we can't trust it.
					lod.Shapes = Array.AsReadOnly(shapes);

					/*pos += 2;
					if (unkCount != 0)
					{
						byte[] unkID = new byte[unkCount];
						short[] unkJumps = new short[unkCount];
						int unkJumpStart = pos;
						for (int u = 0; u < unkCount; u++)
						{
							unkID[u] = _rawData[pos++];
							unkJumps[u] = BitConverter.ToInt16(_rawData, pos);
							pos += 2;
						}
						Crft.Lod.UnknownData[] unks2 = new Crft.Lod.UnknownData[unkCount];
						for (int u = 0; u < unkCount; u++)
						{
							pos = unkJumpStart + u * 3 + unkJumps[u];
							unks2[u] = new Crft.Lod.UnknownData
							{
								Type = _rawData[pos],
								Unknown = unkID[u]
							};
							byte[] data;
							if (unks2[u].Type == 1)
							{
								data = new byte[_rawData[pos + 2] * 3 + 2];
							}
							else
							{
								data = new byte[1];	// don't keep it, haven't figured out how the sizing is done
							}
							ArrayFunctions.TrimArray(_rawData, pos + 1, data);
							readOnly = new bool[data.Length];
							for (int i = 0; i < data.Length; i++) readOnly[i] = true;
							unks2[u].Data = new Indexer<byte>(data, readOnly);
						}
						readOnly = new bool[unkCount];
						for (int i = 0; i < unkCount; i++) readOnly[i] = true;
						lod.UnkData = new Indexer<Crft.Lod.UnknownData>(unks2, readOnly);
					}
					else { lod.UnkData = null; }*/
				}
			}
			Components = Array.AsReadOnly(components);
		}

		/// <summary>Gets the components of the model.</summary>
		public ReadOnlyCollection<Component> Components { get; internal set; }
		/// <summary>Gets the shading data.</summary>
		public ReadOnlyCollection<ReadOnlyCollection<byte>> ShadingSets { get; internal set; }

		/// <summary>Unknown values</summary>
		/// <remarks>Bytes 0x02 through 0x1F</remarks>
		public ReadOnlyCollection<byte> Unknowns { get; internal set; }

		/// <summary>Unknown value</summary>
		/// <remarks>Byte 0x22</remarks>
		public short Unknown { get; internal set; }
	}
}
