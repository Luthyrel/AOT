# Optional online profile and leaderboard (Firebase Spark)

This integration is deliberately optional. The game keeps using its existing local progression and single-player mission flow if Firebase is not configured, offline, or over quota. Online scores are displayed only after Firestore accepts them; the local pending queue is only a retry buffer, never a leaderboard source.

## No-billing setup

1. Create a Firebase project and keep it on the **Spark** plan. Do not attach a billing account or upgrade to Blaze. The current Spark plan does not ask for payment information and stops access to a capped product after its free quota is exhausted instead of charging for overage. Firebase can change its plans in the future, so this is a current no-cost tier, not a guarantee that a vendor will keep a free plan forever.
2. In Firebase Authentication, enable **Anonymous** sign-in. This does not ask the player for a password or login form.
3. Create the default Cloud Firestore database. Do not enable paid Google Cloud products or Cloud Functions.
4. Publish `firestore.rules` to that database. From the Firebase project directory, the Firebase CLI command is `firebase deploy --only firestore:rules` after installing/configuring the CLI. The same rules can be pasted in Firestore Rules in the Firebase Console.
5. Copy the Firebase **Project ID** and **Web API key** into the `AOTFirebaseProjectConfig` asset at `Assets/Resources/AOTFirebaseProjectConfig.asset`.

The Web API key is a public client identifier, not an admin credential. It is expected to ship in the client. Never put a Firebase service-account JSON, private key, or admin token in the game. Authorization is enforced by the rules above. The game makes requests through HTTPS and persists only the anonymous refresh token in PlayerPrefs.

## Rules and identity guarantees

- Nickname IDs are normalized to lowercase ASCII and atomically created with `currentDocument.exists=false`; Firestore commits the nickname claim and the owner's profile in one atomic write. Concurrent claims therefore have one winner.
- Names are permanent claims: a rename reserves the old name forever. This prevents a later account from taking it.
- Only the authenticated UID can create or update that UID's profile. Other players can read the public nickname and aggregate board values but cannot write/delete them.
- `missionReports` are create-only, owner-scoped receipts. A stats update must atomically create a new matching receipt, and its aggregate delta must match that receipt. Rules cap each report and the leaderboard stores additive totals / best streak.
- Anonymous Firebase identities survive ordinary launches because their refresh token is stored locally. With no login/recovery method by design, deleting local app data or reinstalling can orphan that identity and its permanently reserved nickname; this integration cannot recover it without adding a sign-in method.

## Limits and trust boundary

Cloud Firestore's current free database quota is 1 GiB stored, 50,000 document reads/day, 20,000 writes/day, 20,000 deletes/day, and 10 GiB monthly outbound transfer. Reads/writes stop when the applicable Spark limit is exhausted; the game catches service errors and leaves missions playable. The quota, plan and service availability are controlled by Google and can change.

This is a real remote leaderboard, but not cheat-proof. Mission results are produced by a game client (and future co-op would be host-client), so a modified client can invent its own bounded mission reports or submit repeated fake run IDs. Rules prevent cross-player writes, edits, deletes, and oversized single reports; they cannot prove that a Titan was actually killed. Strong anti-cheat needs a trusted authoritative server, which would require paid hosting or a separately free serverless product outside Spark.

## Multiplayer boundary

The project now includes NGO player objects, owner-authoritative player transforms, host-authoritative Titan AI/health/death, party mission start, a live TAB roster, and Unity Relay join codes. Parties are capped at four players. This is a friends-only host-client design; scores are not cheat-proof and there is no host migration. If the host disconnects, clients return to the party page and can continue in solo mode.

Before first use, link the Unity project to a UGS project and enable Anonymous Authentication and Relay. The project currently has no `cloudProjectId`, so Relay cannot connect until that setup is completed. Relay selects a region automatically using the host's QoS; available European locations include Finland, Poland, and the Netherlands, with no Turkey region. Free usage is capped; do not attach billing or upgrade plans. Unity Editor multiplayer testing has not been performed; verify create/join, scene transition, combat, player list, disconnect, and solo fallback manually before relying on co-op.

