#nullable disable warnings
using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ERRFO;

internal sealed class MachineGunLinkEjector
{
	private sealed class LooseLink
	{
		internal readonly GameObject Object;

		internal readonly MeshFilter Filter;

		internal readonly Rigidbody Body;

		internal readonly BoxCollider Collider;
        internal Mesh? BoundMesh;

		internal readonly DebrisContactBatch.BodyState Contacts;

		internal Action? RetireContact;

		internal readonly List<Collider> Ignored = new List<Collider>();

		internal readonly MachineGunDebrisBudget.Ticket Ticket;

		internal LooseLink(GameObject obj, MeshFilter filter, Rigidbody body, BoxCollider collider, Stack<LooseLink> pool)
		{
			LooseLink looseLink = this;
			Object = obj;
			Filter = filter;
			Body = body;
			Collider = collider;
			Contacts = DebrisContactBatch.Create(body, collider, link: true);
			Ticket = new MachineGunDebrisBudget.Ticket(delegate
			{
				MachineGunDebrisSpace.Restore(looseLink.Collider, looseLink.Ignored);
				DebrisContactBatch.Release(looseLink.Contacts);
				if (!(looseLink.Object == null))
				{
					looseLink.Object.SetActive(value: false);
					pool.Push(looseLink);
				}
			}, () => looseLink.Object != null);
            Ticket.Spatial=Contacts.Transform;
		}
	}

	private sealed class Feed
	{
		internal readonly TurretWeapon Weapon;

		internal readonly Transform Muzzle;

		internal int Count;

		internal Vector3 EjectionOffset;

		internal MachineGunDebrisSpace? Space;

		internal Strip? Strip;

		internal Feed(TurretWeapon weapon, Transform muzzle)
		{
			Weapon = weapon;
			Muzzle = muzzle;
		}
	}

	private readonly record struct SupportContact(float Height, Collider? Surface);

	private sealed class Strip
	{
		internal readonly GameObject Object;

		internal readonly MachineGunDebrisBudget.Ticket Ticket;

		private readonly Transform root;

		private const int ReceiverLinks = 5;

		private readonly Transform[] bones = new Transform[55];

		private readonly Vector3[] tripodPath = new Vector3[51];

		private readonly Quaternion[] tripodRotations = new Quaternion[51];

		private readonly SkinnedMeshRenderer renderer;

		internal Feed? Feed;

		internal Vector3 Start;

		internal int Count;

		internal const float Pitch = 0.014f;

		internal MachineGunDebrisSpace? Space;

		internal bool Sleeping;

		internal bool HasFloorSample;

		internal bool SupportDirty;

		internal float Floor;

		private Vector3 forward;

		private Vector3 floorDirection;

		private Vector3 receiverForward;

		private Quaternion localFromWorld;

		private float downwardSpeed;

		private float lastAdvance;

		private int visibleLinks;

		private int tripodPathCount;

		private bool drawn;

		private static readonly Vector2[] PileLayers = new Vector2[8]
		{
			new Vector2(0f, 0f),
			new Vector2(0.014f, 0.011f),
			new Vector2(0.004f, 0.023f),
			new Vector2(0.021f, 0.032f),
			new Vector2(0.009f, 0.044f),
			new Vector2(0.023f, 0.056f),
			new Vector2(0.014f, 0.066f),
			new Vector2(0.03f, 0.077f)
		};

		internal float Fed { get; private set; }

		internal float FallProbe
		{
			get
			{
				if (Feed != null)
				{
					return 0f;
				}
				return (downwardSpeed + 0.65f) * 0.065f;
			}
		}

		private float LeadingStep => (0.5f - ((float)Count - Fed)) * 0.014f;

		internal Strip(Material steel, Action<Strip> release)
		{
			Strip strip = this;
			Ticket = new MachineGunDebrisBudget.Ticket(delegate
			{
				release(strip);
			}, () => strip.Object != null);
			Object = new GameObject("ERRFO ejected ammunition belt")
			{
				layer = 15
			};
			Object.SetActive(value: false);
			root = Object.transform;
            Ticket.Spatial=root;
			for (int num = 0; num < bones.Length; num++)
			{
				bones[num] = M4SplitHatch.Child("Empty link", root).transform;
			}
			renderer = Object.AddComponent<SkinnedMeshRenderer>();
			renderer.sharedMaterial = steel;
			renderer.rootBone = root;
			renderer.sharedMesh = MachineGunLinkMeshes.Strip();
			renderer.bones = bones;
			renderer.quality = SkinQuality.Bone1;
			renderer.shadowCastingMode = ShadowCastingMode.Off;
			renderer.localBounds = new Bounds(Vector3.down * 0.3f, new Vector3(1.65f, 1.65f, 1.65f));
		}

		internal void Begin(Feed feed, int previous)
		{
			Feed = feed;
			Count = previous;
			Fed = previous;
			drawn = false;
			visibleLinks = 0;
			tripodPathCount = 0;
			downwardSpeed = 0f;
			lastAdvance = Time.time;
			Sleeping = false;
			HasFloorSample = false;
			SupportDirty = true;
			Floor = float.NegativeInfinity;
			TrackOutlet(feed, force: true);
			Transform[] array = bones;
			for (int i = 0; i < array.Length; i++)
			{
				array[i].localScale = Vector3.zero;
			}
			Object.SetActive(value: true);
		}

		internal bool TrackOutlet(Feed feed, bool force = false)
		{
			Vector3 vector = feed.Muzzle.TransformPointUnscaled(feed.EjectionOffset);
			receiverForward = feed.Muzzle.forward;
			Vector3 vector2 = Vector3.ProjectOnPlane(receiverForward, Vector3.up);
			if (vector2.sqrMagnitude < 0.01f)
			{
				vector2 = Vector3.Cross(feed.Muzzle.right, Vector3.up);
			}
			vector2.Normalize();
			bool num = force || (vector - root.position).sqrMagnitude > 1E-08f || (vector2 - forward).sqrMagnitude > 1E-07f;
			Start = vector;
			if (num)
			{
				forward = vector2;
				floorDirection = Vector3.Cross(Vector3.up, forward);
				Quaternion rotation = Quaternion.LookRotation(forward);
				localFromWorld = Quaternion.Inverse(rotation);
				root.SetPositionAndRotation(Start, rotation);
			}
			Space = feed.Space;
			return num;
		}

		internal void AdvanceTo(int count, float now)
		{
			UpdateFeeding(now);
			Count = count;
		}

		internal bool UpdateFeeding(float now)
		{
			float fed = Fed;
			Fed = Mathf.MoveTowards(Fed, Count, Mathf.Max(0f, now - lastAdvance) / 0.05f);
			lastAdvance = now;
			if (Fed == fed)
			{
				return !drawn;
			}
			return true;
		}

		internal void FinishFeeding()
		{
			Fed = Count;
		}

		internal void ResumeFalling()
		{
			root.SetParent(null, worldPositionStays: true);
			Start = root.position;
			forward = Vector3.ProjectOnPlane(root.forward, Vector3.up).normalized;
			if (forward.sqrMagnitude < 0.01f)
			{
				forward = Vector3.forward;
			}
			floorDirection = Vector3.Cross(Vector3.up, forward);
			Quaternion rotation = Quaternion.LookRotation(forward);
			root.rotation = rotation;
			localFromWorld = Quaternion.Inverse(rotation);
			downwardSpeed = 0f;
			Sleeping = false;
		}

		internal void Fall(float dt, float floor)
		{
			downwardSpeed += (0f - Physics.gravity.y) * dt;
			float num = Start.y - downwardSpeed * dt;
			if (num <= floor + 0.013f)
			{
				num = floor + 0.013f;
				Sleeping = true;
			}
			Start.y = num;
			root.position = Start;
		}

		internal bool DrawOnTripod(float floor, FixedGunBeltSupport support, bool refreshPath)
		{
			if (refreshPath || tripodPathCount < Count)
			{
				if (!support.Prepare())
				{
					return false;
				}
				BuildTripodPath(floor, support);
			}
			for (int i = 0; i < Count + 5; i++)
			{
				float num = LeadingStep + (float)(i - 5) * 0.014f;
				if (num < 0f)
				{
					DrawReceiverLink(i, num);
					continue;
				}
				float num2 = num / 0.014f + 0.5f;
				int num3 = Mathf.Clamp(Mathf.FloorToInt(num2), 0, Count - 1);
				float t = ((num3 == 0) ? (num / 0.007f) : (num2 - (float)num3));
				bones[i].SetLocalPositionAndRotation(Vector3.Lerp(tripodPath[num3], tripodPath[num3 + 1], t), Quaternion.Slerp(tripodRotations[num3], tripodRotations[num3 + 1], t));
			}
			ShowLinks(Count + 5);
			return true;
		}

		private void BuildTripodPath(float floor, FixedGunBeltSupport support)
		{
			Vector3 vector = Start;
			Vector3 vector2 = Vector3.down;
			float distance = (float)Count * 0.014f + 0.018f;
			float num = support.Below(vector + Vector3.up * 0.006f, distance);
			float num2 = 0f;
			tripodPath[0] = Vector3.zero;
			tripodRotations[0] = LinkRotation(forward, vector2);
			for (int i = 0; i < Count; i++)
			{
				float num3 = ((i == 0) ? 0.007f : 0.014f);
				Vector3 vector3 = vector + Vector3.down * num3;
				float num4 = Mathf.Max(num, floor) + 0.008f;
				if (vector3.y <= num4)
				{
					if (num > floor && vector.y <= num4 + 0.004f)
					{
						float num5 = num3;
						float num6 = support.Below(vector + floorDirection * num5 + Vector3.up * 0.013f, 0.035f);
						if (num6 > floor)
						{
							float num7 = num6 + 0.008f - vector.y;
							num5 = Mathf.Sqrt(Mathf.Max(num3 * num3 - num7 * num7, num3 * num3 * 0.16f));
							float num8 = support.Below(vector + floorDirection * num5 + Vector3.up * 0.013f, 0.035f);
							if (num8 > floor)
							{
								num6 = num8;
							}
							else
							{
								num5 = num3;
							}
							vector3 = vector + floorDirection * num5;
							vector3.y = num6 + 0.008f;
							num = num6;
						}
						else
						{
							vector3 = vector + floorDirection * (num3 * 0.86f) + Vector3.down * (num3 * 0.45f);
							num = support.Below(vector3 + Vector3.up * 0.004f, distance);
						}
					}
					else if (num > floor)
					{
						vector3.y = num4;
					}
					else
					{
						int num9 = (int)(num2 / 0.12f);
						vector3 = vector + (((num9 & 1) == 0) ? floorDirection : (-floorDirection)) * num3;
						if ((int)((num2 + num3) / 0.12f) != num9)
						{
							vector3 += forward * 0.012f;
						}
						vector3.y = num4 + (float)num9 * 0.001f;
						num2 += num3;
					}
				}
				tripodPath[i + 1] = localFromWorld * (vector3 - Start);
				Vector3 vector4 = vector3 - vector;
				if (vector4.sqrMagnitude > 1E-07f)
				{
					vector2 = vector4.normalized;
				}
				Vector3 normalized = Vector3.ProjectOnPlane(forward, vector2).normalized;
				tripodRotations[i + 1] = LinkRotation(normalized, vector2);
				vector = vector3;
			}
			tripodPathCount = Count;
		}

		internal void Draw(float floor)
		{
			root.position = Start;
			float num = Mathf.Max(0f, Start.y - floor - 0.007f);
			bool flag = Feed != null;
			for (int i = ((!flag) ? 5 : 0); i < Count + 5; i++)
			{
				float num2 = LeadingStep + (float)(i - 5) * 0.014f;
				if (num2 < 0f)
				{
					DrawReceiverLink(i, num2);
					continue;
				}
				Vector3 offset = Vector3.down * Mathf.Clamp(num2, 0f, num);
				Vector3 direction = Vector3.down;
				Vector3 face = forward;
				if (num2 > num)
				{
					Fold(num2 - num, out var offset2, out direction);
					offset += offset2;
					face = Vector3.Cross(direction, Vector3.up);
				}
				PlaceLink(i, offset, face, direction);
			}
			if (flag)
			{
				ShowLinks(Count + 5);
			}
		}

		private void DrawReceiverLink(int index, float distance)
		{
			float num = Mathf.Min(0f - distance, 0.064f);
			float f = Mathf.Min(num, 0.02199115f) / 0.014f;
			float num2 = Mathf.Sin(f);
			float num3 = Mathf.Cos(f);
			Vector3 offset = Vector3.up * (0.014f * num2) - floorDirection * (0.014f * (1f - num3) + Mathf.Max(0f, num - 0.02199115f));
			Vector3 vector = floorDirection * num2 - Vector3.up * num3;
			Vector3 vector2 = Vector3.ProjectOnPlane(receiverForward, vector);
			if (vector2.sqrMagnitude < 1E-05f)
			{
				vector2 = forward;
			}
			PlaceLink(index, offset, vector2.normalized, vector);
		}

		private void Fold(float distance, out Vector3 offset, out Vector3 direction)
		{
			int i = 0;
			Vector2 vector = default(Vector2);
			float num = 0f;
			for (; i < PileLayers.Length - 1; i++)
			{
				vector = PileLayers[i + 1] - PileLayers[i];
				num = vector.magnitude * 0.5f;
				float num2 = 0.092f + (float)Math.PI * num;
				if (distance <= num2)
				{
					break;
				}
				distance -= num2;
			}
			float num3 = (((i & 1) == 0) ? 1 : (-1));
			float num4 = ((num3 > 0f) ? 0f : 0.092f) + num3 * Mathf.Min(0.092f, distance);
			Vector2 vector2 = PileLayers[i];
			direction = floorDirection * num3;
			if (distance > 0.092f && i < PileLayers.Length - 1)
			{
				float f = (distance - 0.092f) / num;
				float num5 = Mathf.Sin(f);
				float num6 = Mathf.Cos(f);
				num4 += num3 * num * num5;
				vector2 += vector * ((1f - num6) * 0.5f);
				direction = floorDirection * (num3 * num6) + (forward * vector.x + Vector3.up * vector.y) * (num5 / (2f * num));
			}
			else
			{
				float num7 = Mathf.Min(0.092f, distance) / 0.092f;
				float num8 = (float)(i % 3 - 1) * 0.006f;
				vector2.x += num8 * Mathf.Sin(num7 * (float)Math.PI);
				direction = (direction + forward * (num8 * (float)Math.PI / 0.092f * Mathf.Cos(num7 * (float)Math.PI))).normalized;
			}
			offset = floorDirection * num4 + forward * vector2.x + Vector3.up * vector2.y;
		}

		private void PlaceLink(int index, Vector3 offset, Vector3 face, Vector3 axis)
		{
			bones[index].SetLocalPositionAndRotation(localFromWorld * offset, LinkRotation(face, axis));
		}

		private Quaternion LinkRotation(Vector3 face, Vector3 axis)
		{
			return localFromWorld * Quaternion.LookRotation(face, Vector3.Cross(face, axis));
		}

		private void ShowLinks(int count)
		{
			for (int i = visibleLinks; i < count; i++)
			{
				bones[i].localScale = Vector3.one;
			}
			visibleLinks = count;
			drawn = true;
		}

		internal void HideReceiverLinks()
		{
			for (int i = 0; i < 5; i++)
			{
				bones[i].localScale = Vector3.zero;
			}
		}
	}

	private const int AttachedLimit = 20;

	private const float Step = 1f / 30f;

	private readonly MachineGunDebrisBudget budget;

	private readonly Stack<LooseLink> loosePool = new Stack<LooseLink>();

	private readonly List<Strip> strips = new List<Strip>();

	private readonly List<Strip> restingStrips = new List<Strip>();

	private readonly Stack<Strip> stripPool = new Stack<Strip>();

	private readonly Dictionary<IntPtr, Feed> feeds = new Dictionary<IntPtr, Feed>();

	private readonly List<IntPtr> deadFeeds = new List<IntPtr>();

	private readonly List<Strip> detached = new List<Strip>();

	private Il2CppStructArray<RaycastHit>? hits,supportHits;

	private Material? steel;

	private float nextStep;

	private float nextCleanup;

	private int attachedCount;

	internal bool HasAttachedStrips => attachedCount != 0;

	

	internal int ActiveStripCount => strips.Count;

	internal MachineGunLinkEjector(MachineGunDebrisBudget budget)
	{
		this.budget = budget;
	}

	internal void Fire(MachineGunLinkKind kind, TurretWeapon weapon, Transform muzzle, Vector3 ejectionOffset, bool near, Material? material, MachineGunDebrisSpace? space)
	{
		if (!DebrisSettings.GenerationEnabled||!MountedMachineGunCases.CanGenerate(muzzle.TransformPointUnscaled(ejectionOffset)))
        {
            if(feeds.TryGetValue(muzzle.Pointer,out var far)){far.Count=0;if(far.Strip!=null)Release(far.Strip);}
            return;
        }
		if ((uint)kind <= 1u)
		{
			if (near && material != null)
			{
				Vector3 vector = muzzle.TransformPointUnscaled(ejectionOffset);
				Rigidbody rigidbody = space?.CarrierBody;
				EjectLoose(kind, vector, muzzle.rotation, (rigidbody != null) ? rigidbody.GetPointVelocity(vector) : Vector3.zero, Mathf.Sign(ejectionOffset.x), material, space);
			}
			return;
		}
		if (!feeds.TryGetValue(muzzle.Pointer, out Feed value) || value.Weapon.Pointer != weapon.Pointer || value.Muzzle == null)
		{
			Strip strip = value?.Strip;
			if (strip != null)
			{
				Detach(value, strip);
			}
			value = (feeds[muzzle.Pointer] = new Feed(weapon, muzzle));
		}
		Strip strip2 = value.Strip;
		if (strip2 != null && strip2.Count == 50)
		{
			strip2.UpdateFeeding(Time.time);
			Detach(value, strip2);
		}
		value.EjectionOffset = ejectionOffset;
		if (space != null)
		{
			value.Space = space;
		}
		value.Count++;
		if (near && value.Strip == null && material != null && attachedCount < 20)
		{
			while (stripPool.Count > 0 && stripPool.Peek().Object == null)
			{
				stripPool.Pop();
			}
			Strip strip3 = ((stripPool.Count > 0) ? stripPool.Pop() : new Strip(Steel(material), Release));
			strip3.Begin(value, value.Count - 1);
			strips.Add(strip3);
			value.Strip = strip3;
			attachedCount++;
		}
		value.Strip?.AdvanceTo(value.Count, Time.time);
		if (value.Count == 50)
		{
			value.Count = 0;
		}
	}

	internal void Reload(TurretWeapon weapon)
	{
		foreach (Feed value in feeds.Values)
		{
			if (!(value.Weapon.Pointer != weapon.Pointer))
			{
				Strip strip = value.Strip;
				if (strip != null)
				{
					Detach(value, strip);
				}
				value.Count = 0;
			}
		}
	}

	private void Detach(Feed feed, Strip strip)
	{
		if (feed.Muzzle != null)
		{
			strip.TrackOutlet(feed);
		}
		strip.FinishFeeding();
		if (strip.Object != null)
		{
			DrawAttached(strip, refreshPath: true);
			strip.HideReceiverLinks();
		}
		strip.Feed = null;
		feed.Strip = null;
		attachedCount--;
		budget.Add(strip.Ticket);
	}

	private void Release(Strip strip)
	{
		Feed feed = strip.Feed;
		if (feed != null)
		{
			feed.Strip = null;
			strip.Feed = null;
			attachedCount--;
		}
		strips.Remove(strip);
		restingStrips.Remove(strip);
		if (!(strip.Object == null))
		{
			strip.Object.SetActive(value: false);
			strip.Object.transform.SetParent(null, worldPositionStays: true);
			stripPool.Push(strip);
		}
	}

	internal void WarmMaterial(Material donor)
	{
		Steel(donor);
	}

	private LooseLink CreateLoose(Material material)
	{
		GameObject gameObject = new GameObject("ERRFO ejected ammunition link")
		{
			layer = 15
		};
		gameObject.SetActive(value: false);
		MeshFilter filter = gameObject.AddComponent<MeshFilter>();
		MeshRenderer meshRenderer = gameObject.AddComponent<MeshRenderer>();
		meshRenderer.sharedMaterial = Steel(material);
		meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
		BoxCollider boxCollider = gameObject.AddComponent<BoxCollider>();
		boxCollider.size = new Vector3(0.042f, 0.02f, 0.04f);
		boxCollider.contactOffset = 0.0015f;
		MachineGunDebrisBudget.ConfigureCollision(boxCollider);
		Rigidbody rigidbody = gameObject.AddComponent<Rigidbody>();
		rigidbody.mass = 0.013f;
		rigidbody.angularDrag = 0.15f;
		rigidbody.isKinematic = true;
		rigidbody.detectCollisions = false;
		LooseLink created = new LooseLink(gameObject, filter, rigidbody, boxCollider, loosePool);
		created.RetireContact = delegate
		{
			budget.Remove(created.Ticket);
		};
		return created;
	}

	internal IEnumerator WarmPool(Material material, int limit, Scene scene)
	{
		while (loosePool.Count > 0 && loosePool.Peek().Object == null)
		{
			loosePool.Pop();
		}
		while (stripPool.Count > 0 && stripPool.Peek().Object == null)
		{
			stripPool.Pop();
		}
		int wanted = Math.Max(0, Math.Min(8, (limit < 0) ? 8 : limit) - loosePool.Count);
		for (int i = 0; i < wanted; i++)
		{
			if (!DebrisSettings.GenerationEnabled)
			{
				break;
			}
			LooseLink looseLink = CreateLoose(material);
			SceneManager.MoveGameObjectToScene(looseLink.Object, scene);
			loosePool.Push(looseLink);
			yield return null;
		}
		if (DebrisSettings.GenerationEnabled && stripPool.Count == 0)
		{
			Strip strip = new Strip(Steel(material), Release);
			SceneManager.MoveGameObjectToScene(strip.Object, scene);
			stripPool.Push(strip);
			yield return null;
		}
	}

	private Material Steel(Material donor)
	{
		if (steel != null)
		{
			return steel;
		}
		steel = new Material(donor)
		{
			name = "ERRFO empty ammunition link steel"
		};
		string[] array = new string[2] { "_BaseColor", "_Color" };
		foreach (string name in array)
		{
			if (steel.HasProperty(name))
			{
				steel.SetColor(name, new Color(0.24f, 0.25f, 0.26f, 1f));
			}
		}
		array = new string[4] { "_BaseMap", "_MainTex", "_BumpMap", "_MetallicSpecGlossMap" };
		foreach (string name2 in array)
		{
			if (steel.HasProperty(name2))
			{
				steel.SetTexture(name2, null);
			}
		}
		array = new string[3] { "_NORMALMAP", "_ALPHATEST_ON", "_CROSSFADE_ON" };
		foreach (string keyword in array)
		{
			steel.DisableKeyword(keyword);
		}
		array = new string[4] { "_AlphaTestToggle", "_AlphaClip", "_CrossfadeOn", "_MaskLayerOn" };
		foreach (string name3 in array)
		{
			if (steel.HasProperty(name3))
			{
				steel.SetFloat(name3, 0f);
			}
		}
		RoofMeshCache.Keep(steel);
		return steel;
	}

	internal void EjectLoose(MachineGunLinkKind kind, Vector3 point, Quaternion rotation, Vector3 startSpeed, float side, Material material, MachineGunDebrisSpace? space)
	{
		if (DebrisSettings.GenerationEnabled&&MountedMachineGunCases.CanGenerate(point))
		{
			Mesh mesh = MachineGunLinkMeshes.Loose(kind);
			while (loosePool.Count > 0 && loosePool.Peek().Object == null)
			{
				loosePool.Pop();
			}
			if (loosePool.Count == 0)
			{
				loosePool.Push(CreateLoose(material));
			}
			LooseLink looseLink = loosePool.Pop();
			// Private, immutable ERRFO link meshes. Only resize on actual changes.
            if(!ReferenceEquals(looseLink.BoundMesh,mesh))
            {
                var bounds=mesh.bounds;
                looseLink.Filter.sharedMesh=mesh;
                looseLink.Collider.center=bounds.center;
                looseLink.Collider.size=bounds.size;
                looseLink.BoundMesh=mesh;
            }
            var transform=looseLink.Contacts.Transform;
            var scale=transform.localScale;
            if(scale.x!=1||scale.y!=1||scale.z!=1)transform.localScale=Vector3.one;
            transform.SetPositionAndRotation(point,rotation);
            looseLink.Object.SetActive(value: true);
			Rigidbody rigidbody = space?.CarrierBody;
			looseLink.Body.isKinematic = false;
			looseLink.Body.detectCollisions = DebrisSettings.Physics;
			looseLink.Body.interpolation = RigidbodyInterpolation.Interpolate;
			looseLink.Body.collisionDetectionMode = ((rigidbody != null) ? CollisionDetectionMode.ContinuousSpeculative : CollisionDetectionMode.Discrete);
			looseLink.Body.position = point;
			looseLink.Body.rotation = rotation;
			DebrisContactBatch.Start(looseLink.Contacts, space, looseLink.RetireContact);
			if (DebrisSettings.Physics)
			{
				space?.Apply(looseLink.Collider, looseLink.Ignored);
			}
			looseLink.Body.velocity = startSpeed + rotation * Vector3.right * (side * UnityEngine.Random.Range(1.05f, 1.65f)) - Vector3.up * 0.25f;
			looseLink.Body.angularVelocity = UnityEngine.Random.insideUnitSphere * 14f;
			budget.Add(looseLink.Ticket);
		}
	}

	private SupportContact WorldSupport(Strip strip)
	{
		float length = (float)strip.Count * 0.014f + strip.FallProbe + 0.045f;
		if (hits == null)
		{
			hits = new Il2CppStructArray<RaycastHit>(24L);
		}
		Ray ray = new Ray(strip.Start + Vector3.up * 0.025f, Vector3.down);
		int num = Physics.RaycastNonAlloc(ray, hits, length, -32773, QueryTriggerInteraction.Ignore);
		float height = float.NegativeInfinity;
		Collider surface = null;
		for (int i = 0; i < num; i++)
		{
			RaycastHit raycastHit = hits[i];
			if (raycastHit.normal.y >= .18f && raycastHit.point.y>height && raycastHit.collider is {} candidate && candidate!=null)
			{
				MachineGunDebrisSpace? space = strip.Space;
				if ((space == null || !space.IgnoresMount(candidate)) && (DebrisSettings.Physics || !(candidate.GetComponentInParent<Vehicle>() != null)))
				{
					height = raycastHit.point.y;
					surface = candidate;
				}
			}
		}
		if (DebrisSettings.Physics)
		{
			MachineGunDebrisSpace space2 = strip.Space;
			if (space2 != null)
			{
				// Query the support layer once instead of invoking Collider.Raycast
                // on every piece of a fitted vehicle. Re-test candidates with the
                // original per-shape predicate. Incomplete or mixed sets fall back.
                var set=space2.VehicleSurfaces;
                bool complete=false;
                if(set.ProxyOnly && set.Supports.Count>8)
                {
                    supportHits??=new Il2CppStructArray<RaycastHit>(64L);
                    int found=Physics.RaycastNonAlloc(ray,supportHits,length,1<<VehicleDebrisSurfaces.ProxyLayer,QueryTriggerInteraction.Collide);
                    if(found<supportHits.Length)
                    {
                        for(int j=0;j<found;j++)
                            if(set.TrySupport(supportHits[j].m_Collider,out var support))Probe(support);
                        complete=true;
                    }
                }
                if(!complete)foreach(var support in set.Supports)Probe(support);
                // Custom interior colliders may be registered on a separate layer.
                if(space2.Interior is {} interior)
                    foreach(var support in interior.Surfaces)Probe(support);
			}
		}
		return new SupportContact(height, surface);
		void Probe(Collider support)
		{
			if (!(support == null) && support.enabled && support.gameObject.activeInHierarchy)
			{
				MachineGunDebrisSpace? space3 = strip.Space;
				if ((space3 == null || !space3.IgnoresMount(support)) && support.Raycast(ray, out var hitInfo, length) && !(hitInfo.normal.y < 0.18f) && !(hitInfo.point.y <= height))
				{
					height = hitInfo.point.y;
					surface = support;
				}
			}
		}
	}

	private void DrawAttached(Strip strip, bool refreshPath)
	{
		if (!DebrisSettings.Physics)
		{
			strip.Draw(float.NegativeInfinity);
			return;
		}
		float floor = strip.Floor;
		FixedGunBeltSupport fixedGunBeltSupport = strip.Space?.BeltSupport;
		if (fixedGunBeltSupport == null || !strip.DrawOnTripod(floor, fixedGunBeltSupport, refreshPath))
		{
			strip.Draw(floor);
		}
	}

	internal void SettingsChanged()
	{
		if (DebrisSettings.GenerationEnabled && !DebrisSettings.Physics)
		{
			foreach (Strip restingStrip in restingStrips)
			{
				if (!(restingStrip.Object == null))
				{
					restingStrip.ResumeFalling();
					strips.Add(restingStrip);
				}
			}
			restingStrips.Clear();
		}
		if (!DebrisSettings.GenerationEnabled)
		{
			for (int num = strips.Count - 1; num >= 0; num--)
			{
				Strip strip = strips[num];
				if (strip.Feed != null)
				{
					Release(strip);
				}
				else
				{
					budget.Remove(strip.Ticket);
				}
			}
			for (int num2 = restingStrips.Count - 1; num2 >= 0; num2--)
			{
				budget.Remove(restingStrips[num2].Ticket);
			}
			foreach (Feed value in feeds.Values)
			{
				value.Count = 0;
			}
            return;
		}
		foreach (LooseLink item in loosePool)
		{
			if (item.Collider != null)
			{
				MachineGunDebrisBudget.ConfigureCollision(item.Collider);
			}
			else
			{
			}
		}
	}

    private static bool Inside(Vector3? centre,Vector3 position)=>DebrisSettings.Radius<0||centre.HasValue&&DebrisSettings.WithinSquared((position-centre.Value).sqrMagnitude);
    internal void CullAttachedRadius(Vector3? centre)
    {
        for(int i=strips.Count-1;i>=0;i--)
        {
            var strip=strips[i];if(strip.Feed is not {} feed)continue;
            if(feed.Muzzle!=null)strip.TrackOutlet(feed);
            if(!Inside(centre,strip.Start)){feed.Count=0;Release(strip);}
        }
    }

	internal void Tick(float now, Vector3? centre)
	{
		if (now >= nextCleanup)
		{
			nextCleanup = now + 2f;
			foreach (KeyValuePair<IntPtr, Feed> feed3 in feeds)
			{
				if (feed3.Value.Muzzle == null && feed3.Value.Strip == null)
				{
					deadFeeds.Add(feed3.Key);
				}
			}
			foreach (IntPtr deadFeed in deadFeeds)
			{
				feeds.Remove(deadFeed);
			}
			deadFeeds.Clear();
		}
		if (strips.Count == 0)
		{
			return;
		}
		bool flag = now >= nextStep;
		float dt = 0f;
		if (flag)
		{
			dt = ((nextStep > 0f) ? Mathf.Clamp(now - nextStep + 1f / 30f, 1f / 30f, 0.065f) : (1f / 30f));
			nextStep = now + 1f / 30f;
		}
		Vector3? vector = centre;
		for (int num = strips.Count - 1; num >= 0; num--)
		{
			Strip strip = strips[num];
			if (strip.Object == null)
			{
				if (strip.Feed != null)
				{
					Release(strip);
				}
				else
				{
					budget.Remove(strip.Ticket);
				}
				continue;
			}
			Feed feed = strip.Feed;
			if (feed != null)
			{
				if (feed.Muzzle == null)
				{
					detached.Add(strip);
					continue;
				}
				bool flag2 = strip.TrackOutlet(feed);
                if(!Inside(vector,strip.Start)){feed.Count=0;Release(strip);continue;}
				bool flag3 = strip.UpdateFeeding(now);
				bool flag4 = (flag || !strip.HasFloorSample) && (flag2 || flag3 || strip.SupportDirty);
				if (flag4)
				{
					strip.Floor = WorldSupport(strip).Height;
					strip.HasFloorSample = true;
					strip.SupportDirty = false;
				}
				else if (flag2)
				{
					strip.SupportDirty = true;
				}
				if (strip.Count == 50 && strip.Fed >= (float)strip.Count)
				{
					detached.Add(strip);
				}
				else if (flag4 || flag3)
				{
					DrawAttached(strip, flag4);
				}
			}
			else
			{
				if (!flag || strip.Sleeping)
				{
					continue;
				}
				SupportContact supportContact = WorldSupport(strip);
				if (!DebrisSettings.Physics && strip.Start.y - (float)strip.Count * 0.014f <= supportContact.Height + 0.01f)
				{
					budget.Remove(strip.Ticket);
					continue;
				}
				strip.Fall(dt, supportContact.Height);
                if(!Inside(vector,strip.Start)){budget.Remove(strip.Ticket);continue;}
				strip.Draw(supportContact.Height);
				if (strip.Sleeping)
				{
					Collider surface = supportContact.Surface;
					if ((object)surface != null && surface != null && surface.GetComponentInParent<Vehicle>() != null)
					{
						strip.Object.transform.SetParent(surface.transform, worldPositionStays: true);
					}
					restingStrips.Add(strip);
					strips.RemoveAt(num);
				}
			}
		}
		foreach (Strip item in detached)
		{
			Feed feed2 = item.Feed;
			if (feed2 != null)
			{
				Detach(feed2, item);
			}
		}
		detached.Clear();
	}

	internal void Dispose()
	{
		foreach (LooseLink item in loosePool)
		{
			if (item.Object != null)
			{
				UnityEngine.Object.Destroy(item.Object);
			}
		}
		foreach (Strip strip in strips)
		{
			if (strip.Object != null)
			{
				UnityEngine.Object.Destroy(strip.Object);
			}
		}
		foreach (Strip restingStrip in restingStrips)
		{
			if (restingStrip.Object != null)
			{
				UnityEngine.Object.Destroy(restingStrip.Object);
			}
		}
		foreach (Strip item2 in stripPool)
		{
			if (item2.Object != null)
			{
				UnityEngine.Object.Destroy(item2.Object);
			}
		}
	}
}
internal static class MachineGunEjectionTransform
{
	internal static Vector3 TransformPointUnscaled(this Transform transform, Vector3 point)
	{
		return transform.position + transform.rotation * point;
	}
}
[HarmonyPatch(typeof(TurretWeapon), "Reload")]
internal static class MachineGunLinkReload
{
	private static void Postfix(TurretWeapon __instance, bool __result)
	{
		if (!__result)
		{
			return;
		}
		try
		{
			MountedMachineGunCases.OnReload(__instance);
		}
		catch (Exception error)
		{
			Compatibility.Error("Machine gun links", "reload", error);
		}
	}
}
