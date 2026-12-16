#version 460

#include "common/instancing.slang"
#include "common/animation.slang"
#include "common/morph.slang"

in vec3 vPOSITION;

#include "common/view_constants.slang"

flat out uint sceneObjectId;
flat out uint meshletId;
flat out uint meshId;

void main(void) {
    gl_Position = g_matWorldToProjection * vec4(vec4(vPOSITION + GetMorphOffset(), 1.0) * CalculateSkinTransform(), 1.0);
    InstanceDataStandard instanceData = g_instanceBuffer[gl_BaseInstance];
    sceneObjectId = instanceData.Identification;
    meshId = instanceData.MeshIndex;
    meshletId = gl_DrawID;
}
