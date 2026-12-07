// Тонкая прослойка между Box3D и C#. Здесь только простые числа и массивы, поэтому обновление Box3D
// не сломает C#: сломается (и будет видно при сборке) только этот файл.
#include "box3d/box3d.h"
#include "box3d/collision.h"
#include <stdlib.h>
#include <string.h>

#define PG_API __attribute__( ( visibility( "default" ) ) )

typedef struct
{
	b3WorldId id;
	b3HeightFieldData** fields; // земля: Box3D её не копирует, храним до конца мира
	int fieldCount;
} pg_world;

enum { PG_BOX, PG_SPHERE, PG_CAPSULE, PG_LAND };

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
	const float* heights; // PG_LAND: countX * countX
	int count;
} pg_body_desc;

typedef struct { int user; float position[3], rotation[4], velocity[3]; } pg_move;
typedef struct { int a, b, sensor; } pg_touch;
typedef struct { int hit, user; float point[3], normal[3], fraction; } pg_hit;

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
	return w;
}

PG_API void pg_destroy( pg_world* w )
{
	b3DestroyWorld( w->id );
	for ( int i = 0; i < w->fieldCount; ++i ) b3DestroyHeightField( w->fields[i] );
	free( w->fields );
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
	return x * y * z;
}

static void add_land( pg_world* w, b3BodyId body, const b3ShapeDef* shape, const pg_body_desc* d )
{
	int n = d->count, cells = ( n - 1 ) * ( n - 1 );
	float low = d->heights[0], high = low;
	for ( int i = 1; i < n * n; ++i )
	{
		low = d->heights[i] < low ? d->heights[i] : low;
		high = d->heights[i] > high ? d->heights[i] : high;
	}
	uint8_t* materials = calloc( (size_t)cells, 1 );
	float* heights = malloc( sizeof( float ) * n * n );
	memcpy( heights, d->heights, sizeof( float ) * n * n );
	b3HeightFieldDef def = { 0 };
	def.heights = heights;
	def.materialIndices = materials;
	def.scale = (b3Vec3){ d->size[0] / ( n - 1 ), 1.0f, d->size[2] / ( n - 1 ) };
	def.countX = n;
	def.countZ = n;
	def.globalMinimumHeight = low - 1.0f;
	def.globalMaximumHeight = high + 1.0f;
	b3HeightFieldData* field = b3CreateHeightField( &def );
	free( materials );
	free( heights );
	if ( field == NULL ) return;
	w->fields = realloc( w->fields, sizeof( void* ) * ( w->fieldCount + 1 ) );
	w->fields[w->fieldCount++] = field;
	b3CreateHeightFieldShape( body, shape, field );
}

PG_API uint64_t pg_body_create( pg_world* w, const pg_body_desc* d )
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
	shape.enableSensorEvents = true;
	shape.enableContactEvents = true;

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
	else if ( d->shape == PG_LAND ) add_land( w, id, &shape, d );
	else
	{
		b3Transform at = { c, { { 0, 0, 0 }, 1 } };
		b3BoxHull box = b3MakeTransformedBoxHull( hx, hy, hz, at );
		b3CreateHullShape( id, &shape, &box.base );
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

PG_API int pg_touches( pg_world* w, pg_touch* out, int max )
{
	int n = 0;
	b3ContactEvents contacts = b3World_GetContactEvents( w->id );
	for ( int i = 0; i < contacts.beginCount && n < max; ++i )
		out[n++] = (pg_touch){ user_of( contacts.beginEvents[i].shapeIdA ), user_of( contacts.beginEvents[i].shapeIdB ), 0 };
	b3SensorEvents sensors = b3World_GetSensorEvents( w->id );
	for ( int i = 0; i < sensors.beginCount && n < max; ++i )
		out[n++] = (pg_touch){ user_of( sensors.beginEvents[i].sensorShapeId ), user_of( sensors.beginEvents[i].visitorShapeId ), 1 };
	return n;
}

PG_API pg_hit pg_ray( pg_world* w, const float* origin, const float* way )
{
	b3RayResult r = b3World_CastRayClosest( w->id, pos( origin ), vec( way ), b3DefaultQueryFilter() );
	if ( !r.hit ) return (pg_hit){ 0 };
	return (pg_hit){ 1, user_of( r.shapeId ), { (float)r.point.x, (float)r.point.y, (float)r.point.z },
					 { r.normal.x, r.normal.y, r.normal.z }, r.fraction };
}
