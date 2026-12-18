// Тонкая прослойка между Box3D и C#. Здесь только простые числа и массивы, поэтому обновление Box3D
// не сломает C#: сломается (и будет видно при сборке) только этот файл.
#include "box3d/box3d.h"
#include "box3d/collision.h"
#include <math.h>
#include <stdlib.h>
#include <string.h>

#define PG_API __attribute__( ( visibility( "default" ) ) )

// Ключ собранной игры. При сборке редактор вписывает его сюда, в готовый файл библиотеки, поэтому у каждой сборки он свой.
#define LOCK_SIZE 32
static volatile unsigned char pg_lock_place[LOCK_SIZE * 2] = "PG-ENGINE-GAME-LOCK-PLACE-000001";

// 0 — ключа нет: файлы игры не зашифрованы
PG_API int pg_lock( unsigned char* to )
{
	int any = 0;
	for ( int i = 0; i < LOCK_SIZE; i++ )
	{
		unsigned char stored = pg_lock_place[LOCK_SIZE + i];
		any |= stored;
		to[i] = stored ^ pg_lock_place[i] ^ (unsigned char)( i * 73 + 19 );
	}
	return any != 0;
}

typedef struct
{
	b3WorldId id;
	b3BodyId ground; // неподвижная точка, к которой крепят двери и верёвки
} pg_world;

enum { PG_BOX, PG_SPHERE, PG_CAPSULE, PG_LAND, PG_CYLINDER, PG_MESH };

typedef struct
{
	int motion; // 0 стоит, 1 двигает код, 2 двигает физика
	int shape;
	int sensor;
	int lockRotation;
	int user; // номер объекта: вернётся в событиях
	float position[3], rotation[4], velocity[3];
	float size[3], center[3];
	float mass, friction, bounce, gravity;
	const float* heights; // PG_LAND: countX * countZ
	int countX, countZ;
	uint64_t layer, collides; // слой и с кем сталкивается
	const void* solid; // PG_MESH: b3MeshData у неподвижных, pg_parts у остальных
	float scale[3];
	float low, high; // PG_LAND: между какими высотами она бывает; у соседних кусков одинаковые, иначе на стыке ступенька
	void* field; // PG_LAND: сюда вернётся форма. Box3D её не копирует: убрать после тела, pg_field_destroy
	int planar;  // 2D: тело ходит только в плоскости XY мира и вертится только вокруг Z (Rigidbody2D)
} pg_body_desc;

typedef struct { int user; float position[3], rotation[4], velocity[3]; } pg_move;
// normal смотрит от a к b, speed — с какой скоростью сблизились
typedef struct { int a, b, sensor, end; float point[3], normal[3], speed; } pg_touch;
typedef struct { int user; float point[3], normal[3]; } pg_push;
typedef struct { int hit, user; float point[3], normal[3], fraction; } pg_hit;

static b3QueryFilter only( uint64_t layers )
{
	b3QueryFilter filter = b3DefaultQueryFilter();
	filter.categoryBits = UINT64_MAX;
	filter.maskBits = layers;
	return filter;
}

static b3Vec3 vec( const float* v ) { return (b3Vec3){ v[0], v[1], v[2] }; }
static b3Pos pos( const float* v ) { return (b3Pos){ v[0], v[1], v[2] }; }
static b3Quat quat( const float* q ) { return (b3Quat){ { q[0], q[1], q[2] }, q[3] }; }
static int user_of( b3ShapeId shape ) { return b3Shape_IsValid( shape ) ? (int)(intptr_t)b3Body_GetUserData( b3Shape_GetBody( shape ) ) : -1; }

PG_API pg_world* pg_create( float gravity, int threads )
{
	b3WorldDef def = b3DefaultWorldDef();
	def.gravity = (b3Vec3){ 0, gravity, 0 };
	def.workerCount = (uint32_t)threads;
	pg_world* w = calloc( 1, sizeof( pg_world ) );
	w->id = b3CreateWorld( &def );
	b3BodyDef ground = b3DefaultBodyDef();
	ground.userData = (void*)(intptr_t)-1;
	w->ground = b3CreateBody( w->id, &ground );
	return w;
}

PG_API void pg_destroy( pg_world* w )
{
	b3DestroyWorld( w->id );
	free( w );
}

static float volume( const pg_body_desc* d )
{
	const float pi = 3.14159265f;
	float x = d->size[0], y = d->size[1], z = d->size[2], r = 0.5f * ( x > z ? x : z );
	if ( d->shape == PG_SPHERE )
	{
		r = 0.5f * y > r ? 0.5f * y : r;
		return 4.0f / 3.0f * pi * r * r * r;
	}
	if ( d->shape == PG_CAPSULE )
	{
		float body = y - 2.0f * r > 0 ? y - 2.0f * r : 0;
		return pi * r * r * ( body + 4.0f / 3.0f * r );
	}
	if ( d->shape == PG_CYLINDER ) return pi * 0.25f * x * y * z;
	return x * y * z;
}

// Стенка из PG_SIDES граней: круглее, чем видно глазу. Если x и z разные, получится овал.
#define PG_SIDES 24

static void add_cylinder( b3BodyId body, const b3ShapeDef* shape, b3Vec3 c, float hx, float hy, float hz )
{
	b3Vec3 points[2 * PG_SIDES];
	for ( int i = 0; i < PG_SIDES; ++i )
	{
		float angle = 6.2831853f * i / PG_SIDES, x = c.x + hx * cosf( angle ), z = c.z + hz * sinf( angle );
		points[2 * i] = (b3Vec3){ x, c.y - hy, z };
		points[2 * i + 1] = (b3Vec3){ x, c.y + hy, z };
	}
	b3HullData* hull = b3CreateHull( points, 2 * PG_SIDES, 2 * PG_SIDES );
	if ( hull == NULL ) return;
	b3CreateHullShape( body, shape, hull );
	b3DestroyHull( hull );
}

static void add_land( b3BodyId body, const b3ShapeDef* shape, pg_body_desc* d )
{
	int x = d->countX, z = d->countZ;
	uint8_t* materials = calloc( (size_t)( x - 1 ) * ( z - 1 ), 1 );
	float* heights = malloc( sizeof( float ) * x * z );
	memcpy( heights, d->heights, sizeof( float ) * x * z );
	b3HeightFieldDef def = { 0 };
	def.heights = heights;
	def.materialIndices = materials;
	def.scale = (b3Vec3){ d->size[0] / ( x - 1 ), 1.0f, d->size[2] / ( z - 1 ) };
	def.countX = x;
	def.countZ = z;
	def.globalMinimumHeight = d->low;
	def.globalMaximumHeight = d->high;
	b3HeightFieldData* field = b3CreateHeightField( &def );
	free( materials );
	free( heights );
	d->field = field;
	if ( field == NULL ) return;
	b3CreateHeightFieldShape( body, shape, field );
}

PG_API void pg_field_destroy( void* field ) { b3DestroyHeightField( field ); }

// --- форма модели: сама модель одна, тел с ней сколько угодно -------------------------------------
PG_API void* pg_mesh_create( const float* points, int count, const int* indices, int triangles )
{
	b3MeshDef def = { 0 };
	def.vertices = (b3Vec3*)points;
	def.vertexCount = count;
	def.indices = (int32_t*)indices;
	def.triangleCount = triangles;
	def.weldVertices = true;
	def.weldTolerance = 0.0005f;
	def.identifyEdges = true; // по стыкам треугольников катимся без толчков
	def.clockWiseWinding = true;
	return b3CreateMesh( &def, NULL, 0 );
}

PG_API void pg_mesh_destroy( void* mesh ) { b3DestroyMesh( mesh ); }

// Выпуклые части подвижного тела: у каждой своя оболочка, все в одном теле
typedef struct
{
	int count;
	b3HullData* hulls[];
} pg_parts;

// starts: count + 1 чисел, часть i — точки с starts[i] по starts[i + 1]. NULL — ни одна часть не вышла (все плоские)
PG_API void* pg_parts_create( const float* points, const int* starts, int count )
{
	pg_parts* parts = malloc( sizeof( pg_parts ) + sizeof( b3HullData* ) * (size_t)count );
	parts->count = 0;
	for ( int i = 0; i < count; ++i )
	{
		b3HullData* hull = b3CreateHull( (const b3Vec3*)points + starts[i], starts[i + 1] - starts[i], 64 );
		if ( hull != NULL ) parts->hulls[parts->count++] = hull;
	}
	if ( parts->count > 0 ) return parts;
	free( parts );
	return NULL;
}

PG_API void pg_parts_destroy( void* solid )
{
	pg_parts* parts = solid;
	for ( int i = 0; i < parts->count; ++i ) b3DestroyHull( parts->hulls[i] );
	free( parts );
}

PG_API int pg_parts_count( const void* solid ) { return ( (const pg_parts*)solid )->count; }

// Объём выпуклой оболочки точек; 0 — оболочки нет (точки в одной плоскости)
PG_API float pg_hull_volume( const float* points, int count )
{
	b3HullData* hull = b3CreateHull( (const b3Vec3*)points, count, 64 );
	if ( hull == NULL ) return 0;
	float result = b3ComputeHullMass( hull, 1.0f ).mass;
	b3DestroyHull( hull );
	return result;
}

static int hull_lines( const b3HullData* hull, float* to, int max );

// Рёбра всех частей для гизмо: по две точки на ребро. Возвращает, сколько рёбер.
PG_API int pg_parts_lines( const void* solid, float* to, int max )
{
	const pg_parts* parts = solid;
	int count = 0;
	for ( int i = 0; i < parts->count && count < max; ++i ) count += hull_lines( parts->hulls[i], to + 6 * count, max - count );
	return count;
}

static int hull_lines( const b3HullData* hull, float* to, int max )
{
	const b3HullHalfEdge* edges = b3GetHullEdges( hull );
	const b3Vec3* points = b3GetHullPoints( hull );
	int count = 0;
	for ( int i = 0; i < hull->edgeCount && count < max; ++i )
	{
		if ( edges[i].twin < i ) continue; // каждое ребро записано дважды
		memcpy( to + 6 * count, &points[edges[i].origin], sizeof( b3Vec3 ) );
		memcpy( to + 6 * count + 3, &points[edges[edges[i].twin].origin], sizeof( b3Vec3 ) );
		++count;
	}
	return count;
}

static void add_solid( b3BodyId body, b3ShapeDef* shape, const pg_body_desc* d )
{
	b3Vec3 scale = vec( d->scale );
	if ( d->motion == 0 && d->sensor == 0 )
	{
		b3CreateMeshShape( body, shape, d->solid, scale );
		return;
	}
	const pg_parts* parts = d->solid;
	float v = 0;
	for ( int i = 0; i < parts->count; ++i ) v += b3ComputeHullMass( parts->hulls[i], 1.0f ).mass;
	v *= fabsf( scale.x * scale.y * scale.z );
	shape->density = v > 1e-6f ? d->mass / v : 1.0f; // одна плотность на все части: масса тела делится по их объёму
	b3Transform zero = { { 0, 0, 0 }, { { 0, 0, 0 }, 1 } };
	for ( int i = 0; i < parts->count; ++i ) b3CreateTransformedHullShape( body, shape, parts->hulls[i], zero, scale );
}

PG_API uint64_t pg_body_create( pg_world* w, pg_body_desc* d )
{
	b3BodyDef body = b3DefaultBodyDef();
	body.type = d->motion == 2 ? b3_dynamicBody : d->motion == 1 ? b3_kinematicBody : b3_staticBody;
	body.position = pos( d->position );
	body.rotation = quat( d->rotation );
	body.linearVelocity = vec( d->velocity );
	body.gravityScale = d->gravity;
	body.fixedRotation = d->lockRotation != 0;
	body.userData = (void*)(intptr_t)d->user;
	b3BodyId id = b3CreateBody( w->id, &body );

	b3ShapeDef shape = b3DefaultShapeDef();
	float v = volume( d );
	shape.density = v > 1e-6f ? d->mass / v : 1.0f;
	shape.baseMaterial.friction = d->friction;
	shape.baseMaterial.restitution = d->bounce;
	shape.isSensor = d->sensor != 0;
	shape.filter.categoryBits = d->layer;
	shape.filter.maskBits = d->collides;
	shape.enableSensorEvents = true;
	shape.enableContactEvents = true;
	shape.enableHitEvents = d->motion != 0 && d->sensor == 0; // иначе скорость удара не считается

	b3Vec3 c = vec( d->center );
	float hx = 0.5f * d->size[0], hy = 0.5f * d->size[1], hz = 0.5f * d->size[2], r = hx > hz ? hx : hz;
	if ( d->shape == PG_SPHERE )
	{
		b3Sphere sphere = { c, hy > r ? hy : r };
		b3CreateSphereShape( id, &shape, &sphere );
	}
	else if ( d->shape == PG_CAPSULE && hy > r + 0.001f )
	{
		float h = hy - r;
		b3Capsule capsule = { { c.x, c.y - h, c.z }, { c.x, c.y + h, c.z }, r };
		b3CreateCapsuleShape( id, &shape, &capsule );
	}
	else if ( d->shape == PG_CYLINDER ) add_cylinder( id, &shape, c, hx, hy, hz );
	else if ( d->shape == PG_MESH && d->solid ) add_solid( id, &shape, d );
	else if ( d->shape == PG_LAND ) add_land( id, &shape, d );
	else
	{
		b3Transform at = { c, { { 0, 0, 0 }, 1 } };
		b3BoxHull box = b3MakeTransformedBoxHull( hx, hy, hz, at );
		b3CreateHullShape( id, &shape, &box.base );
	}
	if ( d->planar && d->motion == 2 )
	{
		// замок плоскости: рамка A — у неподвижной точки мира, там, где тело сейчас; рамка B — оси мира в осях тела
		b3MotionLockJointDef lock = b3DefaultMotionLockJointDef();
		lock.base.bodyIdA = w->ground;
		lock.base.bodyIdB = id;
		lock.base.localFrameA.p = body.position;
		lock.base.localFrameA.q = b3Quat_identity;
		lock.base.localFrameB.p = ( b3Vec3 ){ 0, 0, 0 };
		lock.base.localFrameB.q = b3Conjugate( body.rotation );
		lock.lockLinearZ = true;
		lock.lockAngularXY = true;
		b3CreateMotionLockJoint( w->id, &lock );
	}
	return b3StoreBodyId( id );
}

PG_API void pg_body_destroy( uint64_t body )
{
	b3BodyId id = b3LoadBodyId( body );
	if ( b3Body_IsValid( id ) ) b3DestroyBody( id );
}

PG_API void pg_body_place( uint64_t body, const float* p, const float* q )
{
	b3BodyId id = b3LoadBodyId( body );
	if ( !b3Body_IsValid( id ) ) return;
	b3Body_SetTransform( id, pos( p ), quat( q ) );
	b3Body_SetAwake( id, true );
}

// Плавно довести до места за один шаг: так толкают других, а не проходят сквозь них.
PG_API void pg_body_drive( uint64_t body, const float* p, const float* q, float step )
{
	b3BodyId id = b3LoadBodyId( body );
	b3WorldTransform target = { pos( p ), quat( q ) };
	if ( b3Body_IsValid( id ) ) b3Body_SetTargetTransform( id, target, step, true );
}

PG_API void pg_body_velocity( uint64_t body, const float* v )
{
	b3BodyId id = b3LoadBodyId( body );
	if ( !b3Body_IsValid( id ) ) return;
	b3Body_SetLinearVelocity( id, vec( v ) );
	b3Body_SetAwake( id, true );
}

PG_API void pg_step( pg_world* w, float step, int parts ) { b3World_Step( w->id, step, parts ); }

PG_API int pg_moves( pg_world* w, pg_move* out, int max )
{
	b3BodyEvents events = b3World_GetBodyEvents( w->id );
	int n = events.moveCount < max ? events.moveCount : max;
	for ( int i = 0; i < n; ++i )
	{
		const b3BodyMoveEvent* e = events.moveEvents + i;
		b3Vec3 v = b3Body_GetLinearVelocity( e->bodyId );
		out[i] = (pg_move){ (int)(intptr_t)e->userData,
							{ (float)e->transform.p.x, (float)e->transform.p.y, (float)e->transform.p.z },
							{ e->transform.q.v.x, e->transform.q.v.y, e->transform.q.v.z, e->transform.q.s },
							{ v.x, v.y, v.z } };
	}
	return n;
}

// Где ударились: самая глубокая точка касания.
static pg_touch touch_of( const b3ContactBeginTouchEvent* e )
{
	pg_touch t = { user_of( e->shapeIdA ), user_of( e->shapeIdB ), 0, 0 };
	if ( !b3Contact_IsValid( e->contactId ) ) return t;
	b3ContactData data = b3Contact_GetData( e->contactId );
	float deepest = 1e9f;
	b3Pos a = b3Body_GetWorldCenter( b3Shape_GetBody( data.shapeIdA ) );
	for ( int m = 0; m < data.manifoldCount; ++m )
		for ( int i = 0; i < data.manifolds[m].pointCount; ++i )
		{
			const b3ManifoldPoint* p = data.manifolds[m].points + i;
			b3Vec3 n = data.manifolds[m].normal;
			if ( -p->normalVelocity > t.speed ) t.speed = -p->normalVelocity;
			if ( p->separation >= deepest ) continue;
			deepest = p->separation;
			t.point[0] = (float)a.x + p->anchorA.x, t.point[1] = (float)a.y + p->anchorA.y, t.point[2] = (float)a.z + p->anchorA.z;
			t.normal[0] = n.x, t.normal[1] = n.y, t.normal[2] = n.z;
		}
	t.sensor = 0;
	if ( data.shapeIdA.index1 != e->shapeIdA.index1 )
	{
		int swap = t.a;
		t.a = t.b;
		t.b = swap;
	}
	return t;
}

static pg_touch zone_touch( b3ShapeId sensor, b3ShapeId visitor )
{
	pg_touch t = { user_of( sensor ), user_of( visitor ), 1, 0 };
	if ( !b3Shape_IsValid( visitor ) ) return t;
	b3Pos p = b3Body_GetWorldCenter( b3Shape_GetBody( visitor ) );
	t.point[0] = (float)p.x, t.point[1] = (float)p.y, t.point[2] = (float)p.z;
	return t;
}

// Сначала начала, потом концы: коснулись и тут же отлетели — будет и то, и другое.
PG_API int pg_touches( pg_world* w, pg_touch* out, int max )
{
	int n = 0;
	b3ContactEvents c = b3World_GetContactEvents( w->id );
	b3SensorEvents s = b3World_GetSensorEvents( w->id );
	for ( int i = 0; i < c.beginCount && n < max; ++i )
		out[n++] = touch_of( c.beginEvents + i );
	for ( int i = 0; i < s.beginCount && n < max; ++i )
		out[n++] = zone_touch( s.beginEvents[i].sensorShapeId, s.beginEvents[i].visitorShapeId );
	for ( int i = 0; i < c.endCount && n < max; ++i )
		out[n++] = (pg_touch){ user_of( c.endEvents[i].shapeIdA ), user_of( c.endEvents[i].shapeIdB ), 0, 1 };
	for ( int i = 0; i < s.endCount && n < max; ++i )
		out[n++] = (pg_touch){ user_of( s.endEvents[i].sensorShapeId ), user_of( s.endEvents[i].visitorShapeId ), 1, 1 };
	return n;
}

typedef struct { int* list; int count, max; } pg_found;

static bool add_found( b3ShapeId shape, void* context )
{
	pg_found* f = context;
	if ( !b3Shape_IsSensor( shape ) && f->count < f->max ) f->list[f->count++] = user_of( shape );
	return f->count < f->max;
}

// Кто внутри шара.
PG_API int pg_inside( pg_world* w, const float* center, float radius, uint64_t layers, int* out, int max )
{
	pg_found found = { out, 0, max };
	b3Vec3 zero = { 0, 0, 0 };
	b3ShapeProxy ball = { &zero, 1, radius };
	b3World_OverlapShape( w->id, pos( center ), &ball, only( layers ), add_found, &found );
	return found.count;
}

// --- соединения ----------------------------------------------------------------------------
enum { PG_FIXED, PG_HINGE, PG_SLIDER, PG_SPRING, PG_ROPE, PG_BALL };

typedef struct
{
	int kind, user, limited;
	uint64_t a, b; // a == 0 — мир
	float anchorA[3], rotationA[4], anchorB[3], rotationB[4];
	float low, high, hertz, damping, friction, length, force;
} pg_joint_desc;

static void joint_base( pg_world* w, b3JointDef* base, const pg_joint_desc* d )
{
	base->userData = (void*)(intptr_t)d->user;
	base->bodyIdA = d->a ? b3LoadBodyId( d->a ) : w->ground;
	base->bodyIdB = b3LoadBodyId( d->b );
	base->localFrameA = (b3Transform){ vec( d->anchorA ), quat( d->rotationA ) };
	base->localFrameB = (b3Transform){ vec( d->anchorB ), quat( d->rotationB ) };
	if ( d->force > 0 ) base->forceThreshold = d->force;
}

static b3JointId make_distance( pg_world* w, const pg_joint_desc* d )
{
	b3DistanceJointDef j = b3DefaultDistanceJointDef();
	joint_base( w, &j.base, d );
	j.base.collideConnected = true;
	j.length = d->length;
	j.enableSpring = true;
	j.hertz = d->kind == PG_SPRING ? d->hertz : 0.0f;
	j.dampingRatio = d->damping;
	j.enableLimit = d->kind == PG_ROPE; // верёвка только не пускает дальше
	j.minLength = 0.0f;
	j.maxLength = d->length;
	return b3CreateDistanceJoint( w->id, &j );
}

static b3JointId make_hinge( pg_world* w, const pg_joint_desc* d )
{
	b3RevoluteJointDef j = b3DefaultRevoluteJointDef();
	joint_base( w, &j.base, d );
	j.enableSpring = d->hertz > 0;
	j.hertz = d->hertz;
	j.dampingRatio = d->damping;
	j.enableLimit = d->limited != 0;
	j.lowerAngle = d->low;
	j.upperAngle = d->high;
	j.enableMotor = d->friction > 0; // мотор с нулевой скоростью — это трение
	j.maxMotorTorque = d->friction;
	return b3CreateRevoluteJoint( w->id, &j );
}

static b3JointId make_slider( pg_world* w, const pg_joint_desc* d )
{
	b3PrismaticJointDef j = b3DefaultPrismaticJointDef();
	joint_base( w, &j.base, d );
	j.enableSpring = d->hertz > 0;
	j.hertz = d->hertz;
	j.dampingRatio = d->damping;
	j.enableLimit = d->limited != 0;
	j.lowerTranslation = d->low;
	j.upperTranslation = d->high;
	j.enableMotor = d->friction > 0;
	j.maxMotorForce = d->friction;
	return b3CreatePrismaticJoint( w->id, &j );
}

// Шаровое: тряпичная кукла. low — конус вокруг оси z рамки A, high — поворот вокруг себя в обе стороны, радианы;
// friction — трение в суставе (мотор с нулевой скоростью), чтобы кукла не болталась
static b3JointId make_ball( pg_world* w, const pg_joint_desc* d )
{
	b3SphericalJointDef j = b3DefaultSphericalJointDef();
	joint_base( w, &j.base, d );
	j.enableConeLimit = d->limited != 0;
	j.coneAngle = d->low;
	j.enableTwistLimit = d->limited != 0;
	j.lowerTwistAngle = -d->high;
	j.upperTwistAngle = d->high;
	j.enableMotor = d->friction > 0;
	j.maxMotorTorque = d->friction;
	return b3CreateSphericalJoint( w->id, &j );
}

PG_API uint64_t pg_joint_create( pg_world* w, const pg_joint_desc* d )
{
	if ( d->kind == PG_BALL ) return b3StoreJointId( make_ball( w, d ) );
	if ( d->kind == PG_HINGE ) return b3StoreJointId( make_hinge( w, d ) );
	if ( d->kind == PG_SLIDER ) return b3StoreJointId( make_slider( w, d ) );
	if ( d->kind == PG_SPRING || d->kind == PG_ROPE ) return b3StoreJointId( make_distance( w, d ) );
	b3WeldJointDef j = b3DefaultWeldJointDef();
	joint_base( w, &j.base, d );
	return b3StoreJointId( b3CreateWeldJoint( w->id, &j ) );
}

PG_API void pg_joint_destroy( uint64_t joint )
{
	b3JointId id = b3LoadJointId( joint );
	if ( b3Joint_IsValid( id ) ) b3DestroyJoint( id, true );
}

// Двое больше не сталкиваются.
PG_API void pg_ignore( pg_world* w, uint64_t a, uint64_t b )
{
	b3FilterJointDef j = b3DefaultFilterJointDef();
	j.base.bodyIdA = b3LoadBodyId( a );
	j.base.bodyIdB = b3LoadBodyId( b );
	if ( b3Body_IsValid( j.base.bodyIdA ) && b3Body_IsValid( j.base.bodyIdB ) ) b3CreateFilterJoint( w->id, &j );
}

// Что не выдержало: рвём и сообщаем чьё.
PG_API int pg_broken( pg_world* w, int* out, int max )
{
	b3JointEvents events = b3World_GetJointEvents( w->id );
	b3JointId ids[64];
	int n = 0;
	for ( int i = 0; i < events.count && n < max && n < 64; ++i ) ids[n++] = events.jointEvents[i].jointId;
	int found = 0;
	for ( int i = 0; i < n; ++i )
	{
		if ( !b3Joint_IsValid( ids[i] ) ) continue;
		out[found++] = (int)(intptr_t)b3Joint_GetUserData( ids[i] );
		b3DestroyJoint( ids[i], true );
	}
	return found;
}

// --- персонаж ------------------------------------------------------------------------------
#define PG_PLANES 24

typedef struct
{
	b3BodyId self;
	b3CollisionPlane planes[PG_PLANES];
	b3BodyId bodies[PG_PLANES];
	b3Vec3 points[PG_PLANES];
	int count;
	pg_hit hit;
} pg_query;

static bool solid( b3ShapeId shape, const pg_query* q )
{
	return !b3Shape_IsSensor( shape ) && !B3_ID_EQUALS( b3Shape_GetBody( shape ), q->self );
}

static bool mover_filter( b3ShapeId shape, void* context ) { return solid( shape, context ); }

static bool add_plane( b3ShapeId shape, const b3PlaneResult* found, int count, void* context )
{
	pg_query* q = context;
	if ( !solid( shape, q ) ) return true;
	for ( int i = 0; i < count && q->count < PG_PLANES; ++i )
	{
		q->bodies[q->count] = b3Shape_GetBody( shape );
		q->points[q->count] = found[i].point;
		q->planes[q->count++] = (b3CollisionPlane){ found[i].plane, 1e6f, 0.0f, true };
	}
	return true;
}

// Толкнуть предметы, в которые упёрлись: ящик сдвинется, дом — нет.
static void push_bodies( const pg_query* q, b3Vec3 v, float force, float step )
{
	for ( int i = 0; i < q->count; ++i )
	{
		b3BodyId body = q->bodies[i];
		b3Vec3 n = q->planes[i].plane.normal;
		if ( !b3Body_IsValid( body ) || b3Body_GetType( body ) != b3_dynamicBody || n.y > 0.7f ) continue;
		b3Vec3 u = b3Body_GetLinearVelocity( body );
		float closing = -( ( v.x - u.x ) * n.x + ( v.z - u.z ) * n.z );
		if ( closing <= 0.0f ) continue;
		float wanted = b3Body_GetMass( body ) * closing, j = wanted < force * step ? wanted : force * step;
		b3Body_ApplyLinearImpulseToCenter( body, (b3Vec3){ -n.x * j, 0.0f, -n.z * j }, true );
	}
}

static int add_hit( const pg_query* q, int at, b3Vec3 origin, pg_push* hits, int count, int max )
{
	b3BodyId body = q->bodies[at];
	b3Vec3 p = q->points[at], n = q->planes[at].plane.normal;
	if ( !b3Body_IsValid( body ) ) return count;
	int user = (int)(intptr_t)b3Body_GetUserData( body );
	for ( int i = 0; i < count; ++i )
		if ( hits[i].user == user ) return count;
	if ( count < max ) hits[count++] = (pg_push){ user, { origin.x + p.x, origin.y + p.y, origin.z + p.z }, { n.x, n.y, n.z } };
	return count;
}

// Провести капсулу: упёрлась — скользит вдоль. bottom и top — середины её концов над position.
PG_API int pg_slide( pg_world* w, uint64_t self, float* position, float* velocity, float bottom, float top, float radius, float force, float step,
					 uint64_t layers, pg_push* hits, int max )
{
	int found = 0;
	pg_query q = { 0 };
	q.self = b3LoadBodyId( self );
	b3Capsule mover = { { 0, bottom, 0 }, { 0, top, 0 }, radius };
	b3Vec3 v = vec( velocity ), at = vec( position );
	b3Vec3 goal = { at.x + v.x * step, at.y + v.y * step, at.z + v.z * step };
	b3QueryFilter filter = only( layers );
	for ( int i = 0; i < 5; ++i )
	{
		q.count = 0;
		float here[3] = { at.x, at.y, at.z };
		b3World_CollideMover( w->id, pos( here ), &mover, filter, add_plane, &q );
		for ( int n = 0; n < q.count; ++n ) found = add_hit( &q, n, at, hits, found, max );
		b3Vec3 d = b3SolvePlanes( (b3Vec3){ goal.x - at.x, goal.y - at.y, goal.z - at.z }, q.planes, q.count ).delta;
		float f = b3World_CastMover( w->id, pos( here ), &mover, d, filter, mover_filter, &q );
		at = (b3Vec3){ at.x + d.x * f, at.y + d.y * f, at.z + d.z * f };
		if ( f * f * ( d.x * d.x + d.y * d.y + d.z * d.z ) < 1e-6f ) break;
	}
	push_bodies( &q, v, force, step );
	v = b3ClipVector( v, q.planes, q.count );
	position[0] = at.x, position[1] = at.y, position[2] = at.z;
	velocity[0] = v.x, velocity[1] = v.y, velocity[2] = v.z;
	return found;
}

static float nearest( b3ShapeId shape, b3Pos point, b3Vec3 normal, float fraction, uint64_t material, int triangle, int child, void* context )
{
	pg_query* q = context;
	(void)material, (void)triangle, (void)child;
	if ( !solid( shape, q ) ) return -1.0f;
	q->hit = (pg_hit){ 1, user_of( shape ), { (float)point.x, (float)point.y, (float)point.z }, { normal.x, normal.y, normal.z }, fraction };
	return fraction;
}

// Сила в точке тела до конца следующего шага: колёса машины. wake 0 — спящее тело не будить
PG_API void pg_body_push( uint64_t body, const float* force, const float* point, int wake )
{
	b3BodyId id = b3LoadBodyId( body );
	if ( b3Body_IsValid( id ) ) b3Body_ApplyForce( id, vec( force ), pos( point ), wake != 0 );
}

// Где тело и как повёрнуто: части тряпичной куклы
PG_API void pg_body_pose( uint64_t body, float* position, float* rotation )
{
	b3BodyId id = b3LoadBodyId( body );
	if ( !b3Body_IsValid( id ) ) return;
	b3WorldTransform t = b3Body_GetTransform( id );
	position[0] = (float)t.p.x;
	position[1] = (float)t.p.y;
	position[2] = (float)t.p.z;
	rotation[0] = t.q.v.x;
	rotation[1] = t.q.v.y;
	rotation[2] = t.q.v.z;
	rotation[3] = t.q.s;
}

// Скорость точки тела в мире: с учётом вращения
PG_API void pg_body_point_velocity( uint64_t body, const float* point, float* to )
{
	b3BodyId id = b3LoadBodyId( body );
	b3Vec3 v = b3Body_IsValid( id ) ? b3Body_GetWorldPointVelocity( id, pos( point ) ) : (b3Vec3){ 0, 0, 0 };
	memcpy( to, &v, sizeof( b3Vec3 ) );
}

// Провести шар (радиус 0 — луч), не замечая себя.
PG_API pg_hit pg_sweep( pg_world* w, uint64_t self, const float* from, const float* way, float radius, uint64_t layers )
{
	pg_query q = { 0 };
	q.self = b3LoadBodyId( self );
	b3Vec3 zero = { 0, 0, 0 };
	b3ShapeProxy ball = { &zero, 1, radius };
	if ( radius > 0.0f ) b3World_CastShape( w->id, pos( from ), &ball, vec( way ), only( layers ), nearest, &q );
	else b3World_CastRay( w->id, pos( from ), vec( way ), only( layers ), nearest, &q );
	return q.hit;
}
